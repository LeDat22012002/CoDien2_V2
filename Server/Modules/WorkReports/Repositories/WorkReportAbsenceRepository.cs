using Microsoft.EntityFrameworkCore;
using Server.Data;
using Server.Modules.WorkReports.Entities;
using Server.Modules.WorkReports.Repositories.Interfaces;

namespace Server.Modules.WorkReports.Repositories;

public class WorkReportAbsenceRepository(AppDbContext dbContext) : IWorkReportAbsenceRepository
{
    private DbSet<WorkReportAbsence> Absences => dbContext.Set<WorkReportAbsence>();

    public async Task<IReadOnlyList<WorkReportAbsence>> GetByUnitsAsync(
        IReadOnlyCollection<int> unitIds, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        if (unitIds.Count == 0)
        {
            return [];
        }

        return await Absences.AsNoTracking()
            .Where(x => unitIds.Contains(x.WorkReportUnitId) && x.AbsenceDate >= from && x.AbsenceDate <= to)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<WorkReportAbsence>> GetByEmployeesAsync(
        IReadOnlyCollection<int> employeeIds, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        if (employeeIds.Count == 0)
        {
            return [];
        }

        return await Absences.AsNoTracking()
            .Where(x => employeeIds.Contains(x.EmployeeId) && x.AbsenceDate >= from && x.AbsenceDate <= to)
            .ToListAsync(cancellationToken);
    }

    public Task<WorkReportAbsence?> FindAsync(int employeeId, DateOnly date, CancellationToken cancellationToken) =>
        Absences.FirstOrDefaultAsync(x => x.EmployeeId == employeeId && x.AbsenceDate == date, cancellationToken);

    public void Add(WorkReportAbsence absence) => Absences.Add(absence);

    public void Remove(WorkReportAbsence absence) => Absences.Remove(absence);
}