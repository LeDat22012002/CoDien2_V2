using Microsoft.EntityFrameworkCore;
using Server.Data;
using Server.Modules.Employees.Services.Interfaces;
using Server.Modules.WorkReports.DTOs;
using Server.Modules.WorkReports.Entities;
using Server.Modules.WorkReports.Repositories.Interfaces;
using Server.Modules.WorkReports.Services.Interfaces;
using Server.Shared.Exceptions;

namespace Server.Modules.WorkReports.Services;

/// <summary>
/// Tab "Nhân sự tổ" của báo cáo (01/12/2026): nhân sự từng tổ/kíp theo sơ đồ, tick vắng cả ngày, có mặt so với nhân lực
/// quy đổi theo ngày / tuần. Quyền tick = quyền sửa báo cáo của tổ/kíp, chỉ khi báo cáo đang mở (hoặc đã mở khóa).
/// </summary>
public class WorkReportAttendanceService(
    IWeeklyFormService formService,
    WorkReportPlanSync planSync,
    IWorkReportItemRepository reportItemRepository,
    IWorkReportAbsenceRepository absenceRepository,
    IWorkerOptionService workerOptionService,
    IWorkReportUnitRepository unitRepository,
    IEmployeeService employeeService,
    IWorkWeekService weekService,
    IOrgTreeProvider orgTreeProvider,
    IWorkReportNotifier notifier,
    IUnitOfWork unitOfWork) : IWorkReportAttendanceService
{
    private const string Phase = WorkReportPhases.Report;

    public async Task<WorkReportAttendanceSheetDto> GetSheetAsync(
        WorkReportAttendanceRequest request, CancellationToken cancellationToken)
    {
        var contexts = await formService.GetVisibleFormsAsync(
            request.WorkshopId, request.WeekId, Phase, null, cancellationToken);
        var unitFilter = new WorkReportGridRequest { UnitIds = request.UnitIds }.ParseUnitIds();
        if (unitFilter is not null)
        {
            contexts = contexts.Where(x => unitFilter.Contains(x.Form.WorkReportUnitId)).ToList();
        }

        // Phút công việc theo ngày lấy từ dòng báo cáo (dòng kế hoạch tự đồng bộ sang)
        await planSync.SyncForReadAsync(contexts, cancellationToken);

        var week = await weekService.GetByIdAsync(request.WeekId, request.WorkshopId, cancellationToken);
        var formIds = contexts.Select(x => x.Form.Id).ToList();
        var works = (await reportItemRepository.GetByFormIdsAsync(formIds, cancellationToken))
            .ToLookup(
                x => x.WeeklyFormId,
                x => new AttendanceWork(x.StartDate, x.EndDate, WorkItemMapper.EffectiveActualMinutes(x)));
        var absences = (await absenceRepository.GetByUnitsAsync(
                contexts.Select(x => x.Form.WorkReportUnitId).Distinct().ToList(), week.StartDate, week.EndDate,
                cancellationToken))
            .ToLookup(x => x.WorkReportUnitId);

        // Form cá nhân (13/12/2026): nhân sự = KS được phân công đơn vị (mỗi KS 1 đơn vị), không phải cả đội trên sơ đồ
        var personalEngineers = await GetPersonalEngineersAsync(contexts, cancellationToken);

        var units = new List<WorkAttendanceUnitDto>();
        foreach (var context in contexts)
        {
            var form = context.Form;
            var unitAbsences = absences[form.WorkReportUnitId].ToList();
            units.Add(new WorkAttendanceUnitDto
            {
                FormId = form.Id,
                UnitId = form.WorkReportUnitId,
                OrderLabel = WeeklyFormRules.ToRoman(context.OrderNo),
                UnitName = form.UnitName,
                LaborType = form.LaborType,
                CanEdit = context.CanUpdateNow,
                Status = context.ReportState.Status,
                Members = await GetMembersAsync(
                    form.WorkReportUnitId, unitAbsences,
                    context.IsPersonal ? personalEngineers[form.WorkReportUnitId].ToHashSet() : null,
                    cancellationToken),
                Attendance = WorkAttendanceCalculator.ForUnit(
                    form, week.StartDate, week.EndDate, unitAbsences, works[form.Id], isWholeWeek: true),
            });
        }

        var tree = await orgTreeProvider.GetAsync(cancellationToken);
        var workshopName = tree.GetName(request.WorkshopId);
        var isPersonal = (await formService.GetPersonalWorkshopIdsAsync(cancellationToken)).Contains(request.WorkshopId);
        return new WorkReportAttendanceSheetDto
        {
            WorkshopId = request.WorkshopId,
            WorkshopName = workshopName,
            Title = $"{(isPersonal ? "NHÂN SỰ" : "NHÂN SỰ TỔ")} – {workshopName} · Tuần {week.IsoWeek:D2} Tháng {week.LabelMonth:D2}/{week.LabelYear}",
            Week = week,
            Dates = WorkAttendanceCalculator.DaysOf(week.StartDate, week.EndDate).ToList(),
            Units = units,
            Total = WorkAttendanceCalculator.Total(units.Select(x => x.Attendance).ToList()),
            IsPersonal = isPersonal,
        };
    }

    public async Task SetAbsenceAsync(int formId, SetWorkAbsenceRequest request, CancellationToken cancellationToken)
    {
        // Quyền sửa báo cáo của tổ/kíp + báo cáo đang mở
        var context = await formService.GetContextAsync(formId, Phase, WorkItemAction.Update, cancellationToken);
        var form = context.Form;
        var week = context.Week;

        if (request.Date < week.StartDate || request.Date > week.EndDate)
        {
            throw Invalid("date", $"Ngày vắng phải trong tuần {week.IsoWeek:D2} ({week.StartDate:dd/MM} – {week.EndDate:dd/MM/yyyy}).");
        }

        // Form cá nhân (13/12/2026): KS tự tick ngày vắng của mình; trưởng / phó nhóm, quản lý tick được mọi người
        if (context.IsPersonal && !WorkItemSupport.IsRowUnrestricted(context.Access.Role)
            && await employeeService.GetCurrentEmployeeIdAsync(cancellationToken) != request.EmployeeId)
        {
            throw new ForbiddenException("Chỉ tick được ngày vắng của chính mình.");
        }

        if (!WorkAttendanceCalculator.IsWorkday(request.Date, WorkAttendanceCalculator.IsShift(form.LaborType)))
        {
            throw Invalid("date", "Tổ hành chính không làm Chủ nhật, không cần đánh vắng.");
        }

        var existing = await absenceRepository.FindAsync(request.EmployeeId, request.Date, cancellationToken);
        if (request.IsAbsent)
        {
            if (existing is not null)
            {
                if (existing.WorkReportUnitId != form.WorkReportUnitId)
                {
                    throw new BusinessException("Người này đã được đánh vắng ngày này ở tổ/kíp khác.");
                }

                return;
            }

            var members = await workerOptionService.GetUnitMembersAsync(form.WorkReportUnitId, cancellationToken);
            if (members.All(x => x.EmployeeId != request.EmployeeId))
            {
                throw Invalid("employeeId", "Chỉ đánh vắng được nhân viên thuộc tổ/kíp này trên sơ đồ tổ chức.");
            }

            // Form cá nhân: chỉ KS được phân công đơn vị này
            if (context.IsPersonal
                && (await GetPersonalEngineersAsync([context], cancellationToken))[form.WorkReportUnitId]
                    .All(id => id != request.EmployeeId))
            {
                throw Invalid("employeeId", "Chỉ đánh vắng được kỹ sư được phân công đơn vị này.");
            }

            absenceRepository.Add(new WorkReportAbsence
            {
                WorkReportUnitId = form.WorkReportUnitId,
                EmployeeId = request.EmployeeId,
                AbsenceDate = request.Date,
            });
        }
        else
        {
            if (existing is null)
            {
                return;
            }

            if (existing.WorkReportUnitId != form.WorkReportUnitId)
            {
                throw new BusinessException("Ngày vắng này do tổ/kíp khác ghi nhận, bỏ tick ở tổ/kíp đó.");
            }

            absenceRepository.Remove(existing);
        }

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException) when (request.IsAbsent)
        {
            // Người khác vừa tick cùng người cùng ngày (trùng chỉ mục): coi như đã vắng
            return;
        }
        finally
        {
            // "Cả tổ" của kế hoạch bỏ người vắng khi đồng bộ sang báo cáo (vắng tính theo nhân viên, mọi tổ/kíp)
            WorkReportPlanSync.MarkAllChanged();
        }

        // Lưới / tổng hợp của người khác đang mở tải lại (cảnh báo quy đổi, danh sách chọn người)
        await notifier.FormChangedAsync(form, Phase);
    }

    /// <summary>KS đang được phân công của các đơn vị form cá nhân (theo đơn vị).</summary>
    private async Task<ILookup<int, int>> GetPersonalEngineersAsync(
        IReadOnlyList<WeeklyFormContext> contexts, CancellationToken cancellationToken)
    {
        var unitIds = contexts.Where(x => x.IsPersonal).Select(x => x.Form.WorkReportUnitId).Distinct().ToList();
        if (unitIds.Count == 0)
        {
            return Array.Empty<int>().ToLookup(x => x, x => x);
        }

        return (await unitRepository.GetActiveEngineersAsync(
                unitIds, DateOnly.FromDateTime(DateTime.Now), cancellationToken))
            .ToLookup(x => x.WorkReportUnitId, x => x.EmployeeId);
    }

    /// <summary>
    /// Nhân viên tổ/kíp trên sơ đồ + người có ngày vắng trong tuần nhưng đã rời tổ (giữ để xem lại).
    /// onlyEmployeeIds (form cá nhân): chỉ những người này (KS được phân công).
    /// </summary>
    private async Task<IReadOnlyList<WorkAttendanceMemberDto>> GetMembersAsync(
        int unitId, IReadOnlyList<WorkReportAbsence> absences, IReadOnlySet<int>? onlyEmployeeIds,
        CancellationToken cancellationToken)
    {
        var absentDates = absences
            .GroupBy(x => x.EmployeeId)
            .ToDictionary(x => x.Key, x => (IReadOnlyList<DateOnly>)x.Select(a => a.AbsenceDate).Distinct().Order().ToList());

        var members = (await workerOptionService.GetUnitMembersAsync(unitId, cancellationToken))
            .Where(x => onlyEmployeeIds is null || onlyEmployeeIds.Contains(x.EmployeeId))
            .Select(x => new WorkAttendanceMemberDto
            {
                EmployeeId = x.EmployeeId,
                EmpCode = x.EmpCode,
                FullName = x.FullName,
                LevelName = string.IsNullOrWhiteSpace(x.LevelName) ? null : x.LevelName,
                OrgUnitName = string.IsNullOrWhiteSpace(x.OrgUnitName) ? null : x.OrgUnitName,
                AbsentDates = absentDates.GetValueOrDefault(x.EmployeeId, []),
            })
            .ToList();

        // Form cá nhân: KS được phân công nhưng không nằm trong đơn vị trên sơ đồ vẫn hiện để tick vắng
        if (onlyEmployeeIds is not null)
        {
            var assignedMissing = onlyEmployeeIds.Except(members.Select(x => x.EmployeeId)).ToList();
            if (assignedMissing.Count > 0)
            {
                var assigned = await employeeService.GetBriefsAsync(assignedMissing, cancellationToken);
                members.AddRange(assigned.Select(x => new WorkAttendanceMemberDto
                {
                    EmployeeId = x.Id,
                    EmpCode = x.EmpCode,
                    FullName = x.FullName,
                    AbsentDates = absentDates.GetValueOrDefault(x.Id, []),
                }));
            }
        }

        var missingIds = absentDates.Keys.Except(members.Select(x => x.EmployeeId)).ToList();
        if (missingIds.Count > 0)
        {
            var briefs = await employeeService.GetBriefsAsync(missingIds, cancellationToken);
            members.AddRange(briefs.Select(x => new WorkAttendanceMemberDto
            {
                EmployeeId = x.Id,
                EmpCode = x.EmpCode,
                FullName = x.FullName,
                IsCurrentMember = false,
                AbsentDates = absentDates.GetValueOrDefault(x.Id, []),
            }));
        }

        return members;
    }

    private static ValidationException Invalid(string field, string message) =>
        new("Dữ liệu không hợp lệ.", new Dictionary<string, string[]> { [field] = [message] });
}