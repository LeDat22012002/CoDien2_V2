using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Server.Modules.WorkReports.Entities;

namespace Server.Data.Configurations;

public class WorkReportAbsenceConfiguration : IEntityTypeConfiguration<WorkReportAbsence>
{
    public void Configure(EntityTypeBuilder<WorkReportAbsence> builder)
    {
        builder.ToTable("WorkReportAbsence", "dbo");

        builder.HasKey(x => x.Id);

        // Xóa mềm của chính bảng + ẩn theo đơn vị báo cáo đã xóa mềm
        builder.HasQueryFilter(x => !x.IsDeleted && !x.WorkReportUnit.IsDeleted);

        builder.Property(x => x.AbsenceDate).HasColumnType("date");

        // Mỗi người mỗi ngày 1 dòng (chưa xóa)
        builder.HasIndex(x => new { x.EmployeeId, x.AbsenceDate }).IsUnique().HasFilter("[IsDeleted] = 0");
        builder.HasIndex(x => new { x.WorkReportUnitId, x.AbsenceDate });

        builder.HasOne(x => x.WorkReportUnit)
            .WithMany()
            .HasForeignKey(x => x.WorkReportUnitId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}