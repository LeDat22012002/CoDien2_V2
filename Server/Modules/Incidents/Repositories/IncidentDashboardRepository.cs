using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Server.Data;
using Server.Modules.Incidents.DTOs;
using Server.Modules.Incidents.Entities;
using Server.Modules.Incidents.Repositories.Interfaces;

namespace Server.Modules.Incidents.Repositories;

/// <summary>Toàn bộ thống kê group/count dưới SQL, không kéo dữ liệu thô về RAM.</summary>
public class IncidentDashboardRepository(AppDbContext dbContext) : IIncidentDashboardRepository
{
    public async Task<IReadOnlyList<GroupStatisticDto>> CountByGroupAsync(
        int year, int? workshopId, Expression<Func<Incident, string>> key, CancellationToken cancellationToken) =>
        await InYear(year, workshopId)
            .GroupBy(key)
            .Select(g => new GroupStatisticDto { Name = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<DurationRow<TKey>>> SumRepairSecondsByGroupAsync<TKey>(
        int year, int? workshopId, Expression<Func<Incident, TKey>> key, CancellationToken cancellationToken) =>
        await InYear(year, workshopId)
            .Where(x => x.RepairStartedAt != null && x.RepairFinishedAt != null)
            .GroupBy(key)
            .Select(g => new DurationRow<TKey>
            {
                Key = g.Key,
                // DATEDIFF theo giây rồi cộng kiểu bigint; mốc đã được kiểm tra bắt đầu ≤ xong khi lưu
                TotalSeconds = g.Sum(x =>
                    (long)EF.Functions.DateDiffSecond(x.RepairStartedAt!.Value, x.RepairFinishedAt!.Value)),
                Count = g.Count(),
            })
            .ToListAsync(cancellationToken);

    public Task<int> CountMissingRepairTimesAsync(int year, int? workshopId, CancellationToken cancellationToken) =>
        InYear(year, workshopId)
            .CountAsync(x => x.RepairStartedAt == null || x.RepairFinishedAt == null, cancellationToken);

    public Task<int> CountAffectsProductionAsync(int year, int? workshopId, CancellationToken cancellationToken) =>
        InYear(year, workshopId).CountAsync(x => x.AffectsProduction, cancellationToken);

    /// <summary>
    /// Quy tắc quá hạn giống hệt getIncidentWarnings ở Client (incidentWarnings.ts) để số trên dashboard
    /// khớp số dòng tô đỏ ở danh sách. 1 báo cáo dính nhiều lỗi chỉ đếm 1 lần ở OverdueCount.
    /// </summary>
    public async Task<IReadOnlyList<WorkshopCountRow>> CountByWorkshopAsync(
        int year, int? workshopId, DateTime now, CancellationToken cancellationToken)
    {
        var analysisThreshold = IncidentRules.GetOverdueThreshold(now, IncidentRules.AnalysisDueDays);
        var supplementThreshold = IncidentRules.GetOverdueThreshold(now, IncidentRules.SupplementDueDays);
        var incidentReportThreshold = IncidentRules.GetOverdueThreshold(now, IncidentRules.IncidentReportDueDays);
        var incidentReportFrom = IncidentRules.IncidentReportRequiredFrom;
        const string exemptType = IncidentRules.SupplementExemptType;
        const int reportRequiredSeconds = IncidentRules.ReportRequiredDowntimeMinutes * 60;

        return await InYear(year, workshopId)
            .Select(x => new
            {
                x.WorkshopId,
                // Quá 7 ngày chưa đủ Nguyên nhân / Nguyên nhân gốc / Hành động
                IsAnalysisOverdue = x.ReportedAt <= analysisThreshold
                                    && (string.IsNullOrWhiteSpace(x.Cause)
                                        || string.IsNullOrWhiteSpace(x.RootCause)
                                        || string.IsNullOrWhiteSpace(x.CorrectiveAction)),
                // Ảnh hưởng SX (trừ Công nghệ), quá 3 ngày: thiếu Số order, hoặc thiếu Link biên bản
                // khi dừng máy (nhận thông tin → bàn giao) quá 90 phút
                IsSupplementOverdue = x.AffectsProduction
                                      && x.IncidentType != exemptType
                                      && x.ReportedAt <= supplementThreshold
                                      && (string.IsNullOrWhiteSpace(x.OrderNumber)
                                          || (x.ReceivedAt != null && x.HandedOverAt != null
                                              && EF.Functions.DateDiffSecond(x.ReceivedAt.Value, x.HandedOverAt.Value)
                                              > reportRequiredSeconds
                                              && string.IsNullOrWhiteSpace(x.ReportLink))),
                // Ảnh hưởng SX, nhập từ ngày áp dụng, quá 5 ngày chưa có Link báo cáo sự cố
                IsIncidentReportOverdue = x.AffectsProduction
                                          && x.ReportedAt >= incidentReportFrom
                                          && x.ReportedAt <= incidentReportThreshold
                                          && string.IsNullOrWhiteSpace(x.IncidentReportLink),
            })
            .GroupBy(x => x.WorkshopId)
            .Select(g => new WorkshopCountRow
            {
                WorkshopId = g.Key,
                Count = g.Count(),
                AnalysisOverdueCount = g.Sum(x => x.IsAnalysisOverdue ? 1 : 0),
                SupplementOverdueCount = g.Sum(x => x.IsSupplementOverdue ? 1 : 0),
                IncidentReportOverdueCount = g.Sum(x => x.IsIncidentReportOverdue ? 1 : 0),
                OverdueCount = g.Sum(x =>
                    x.IsAnalysisOverdue || x.IsSupplementOverdue || x.IsIncidentReportOverdue ? 1 : 0),
                // Số báo cáo dính từ 2 lỗi trở lên
                MultiOverdueCount = g.Sum(x =>
                    (x.IsAnalysisOverdue ? 1 : 0) + (x.IsSupplementOverdue ? 1 : 0)
                    + (x.IsIncidentReportOverdue ? 1 : 0) >= 2 ? 1 : 0),
            })
            .ToListAsync(cancellationToken);
    }

    public Task<List<RepeatedEquipmentDto>> GetRepeatedEquipmentAsync(
        int year, int? workshopId, int threshold, CancellationToken cancellationToken) =>
        InYear(year, workshopId)
            .GroupBy(x => x.EquipmentCode)
            .Where(g => g.Count() > threshold)
            .Select(g => new RepeatedEquipmentDto
            {
                EquipmentCode = g.Key,
                EquipmentName = g.Max(x => x.EquipmentName),
                DeviceName = g.Max(x => x.DeviceName),
                WorkshopId = g.Max(x => x.WorkshopId),
                Count = g.Count(),
                LastReportedAt = g.Max(x => x.ReportedAt),
            })
            .OrderByDescending(x => x.Count)
            .ThenBy(x => x.EquipmentCode)
            .ToListAsync(cancellationToken);

    public Task<int> CountRepeatedEquipmentAsync(
        int year, int? workshopId, int threshold, CancellationToken cancellationToken) =>
        InYear(year, workshopId)
            .GroupBy(x => x.EquipmentCode)
            .Where(g => g.Count() > threshold)
            .CountAsync(cancellationToken);

    /// <summary>Báo cáo có ReportedAt thuộc năm; dữ liệu import Excel (ReportedAt null) không nằm trong thống kê.</summary>
    private IQueryable<Incident> InYear(int year, int? workshopId)
    {
        var from = new DateTime(year, 1, 1);
        var to = from.AddYears(1);

        var query = dbContext.Set<Incident>().AsNoTracking()
            .Where(x => x.ReportedAt >= from && x.ReportedAt < to);

        return workshopId is { } id ? query.Where(x => x.WorkshopId == id) : query;
    }
}