using Server.Modules.WorkReports.Entities;

namespace Server.Modules.WorkReports.Repositories.Interfaces;

public interface IWorkReportAbsenceRepository
{
    /// <summary>Vắng của các tổ/kíp trong [from, to] (không tracking).</summary>
    Task<IReadOnlyList<WorkReportAbsence>> GetByUnitsAsync(
        IReadOnlyCollection<int> unitIds, DateOnly from, DateOnly to, CancellationToken cancellationToken);

    /// <summary>Vắng của các nhân viên trong [from, to], mọi tổ/kíp (không tracking).</summary>
    Task<IReadOnlyList<WorkReportAbsence>> GetByEmployeesAsync(
        IReadOnlyCollection<int> employeeIds, DateOnly from, DateOnly to, CancellationToken cancellationToken);

    /// <summary>Dòng vắng (chưa xóa) của 1 người 1 ngày, tracking.</summary>
    Task<WorkReportAbsence?> FindAsync(int employeeId, DateOnly date, CancellationToken cancellationToken);

    void Add(WorkReportAbsence absence);

    void Remove(WorkReportAbsence absence);
}