using ChildGuard.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ChildGuard.Infrastructure.Persistence.Configurations;

public class BusTripConfiguration : IEntityTypeConfiguration<BusTrip>
{
    public void Configure(EntityTypeBuilder<BusTrip> b)
    {
        b.HasKey(x => x.BusTripId);
        b.Property(x => x.Version).IsConcurrencyToken();
        b.Ignore(x => x.IsOpen);
        // One open (Active or Paused) trip per bus and per driver, enforced by the database: the computed keys are the
        // id while open and NULL otherwise, and unique indexes allow many NULLs. PostgreSQL: ApplyPostgresMappings.
        b.Property(x => x.OpenBusKey)
            .HasComputedColumnSql("CASE WHEN `State` IN (1, 2) THEN `BusId` ELSE NULL END", stored: true);
        b.Property(x => x.OpenDriverKey)
            .HasComputedColumnSql("CASE WHEN `State` IN (1, 2) THEN `DriverId` ELSE NULL END", stored: true);
        b.HasIndex(x => x.OpenBusKey).IsUnique();
        b.HasIndex(x => x.OpenDriverKey).IsUnique();
        b.HasIndex(x => new { x.ServiceDate, x.BusId });
        b.HasIndex(x => new { x.DriverId, x.StartedAt });

        // History: RESTRICT (MySQL 8 also refuses CASCADE on columns a stored computed column uses).
        b.HasOne(x => x.Bus).WithMany().HasForeignKey(x => x.BusId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Route).WithMany().HasForeignKey(x => x.RouteId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Driver).WithMany().HasForeignKey(x => x.DriverId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class TripHandoverConfiguration : IEntityTypeConfiguration<TripHandover>
{
    public void Configure(EntityTypeBuilder<TripHandover> b)
    {
        b.HasKey(x => x.TripHandoverId);
        b.Property(x => x.Version).IsConcurrencyToken();
        b.Property(x => x.MaskedCardUid).IsRequired().HasMaxLength(40);
        b.Property(x => x.RejectCode).HasMaxLength(40);
        b.Property(x => x.RejectMessage).HasMaxLength(300);
        b.Property(x => x.ScanId).IsRequired().HasMaxLength(64);
        // A resend of the same scan (offline retry) finds the original instead of scanning again.
        b.HasIndex(x => new { x.BusTripId, x.ScanId }).IsUnique();
        b.HasIndex(x => new { x.StudentId, x.ReceivedAt });
        b.HasIndex(x => new { x.BusTripId, x.State });

        b.HasOne(x => x.Trip).WithMany().HasForeignKey(x => x.BusTripId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Student).WithMany().HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.RfidCard).WithMany().HasForeignKey(x => x.RfidCardId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Stop).WithMany().HasForeignKey(x => x.RouteStopId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Guardian).WithMany().HasForeignKey(x => x.GuardianId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.JourneyEvent).WithMany().HasForeignKey(x => x.JourneyEventId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class TripDiscrepancyConfiguration : IEntityTypeConfiguration<TripDiscrepancy>
{
    public void Configure(EntityTypeBuilder<TripDiscrepancy> b)
    {
        b.HasKey(x => x.TripDiscrepancyId);
        b.Property(x => x.Resolution).HasMaxLength(500);
        b.HasIndex(x => new { x.BusTripId, x.StudentId, x.Kind }).IsUnique();
        b.HasIndex(x => x.ResolvedAt);
        b.HasOne(x => x.Trip).WithMany().HasForeignKey(x => x.BusTripId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Student).WithMany().HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class DriverDeviceConfiguration : IEntityTypeConfiguration<DriverDevice>
{
    public void Configure(EntityTypeBuilder<DriverDevice> b)
    {
        b.HasKey(x => x.DriverDeviceId);
        b.Ignore(x => x.IsActive);
        b.Property(x => x.TokenHash).IsRequired().HasMaxLength(64);
        b.HasIndex(x => x.TokenHash).IsUnique();
        b.Property(x => x.Label).HasMaxLength(100);
        b.HasOne(x => x.Driver).WithMany(x => x.Devices).HasForeignKey(x => x.DriverId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class DriverActivationCodeConfiguration : IEntityTypeConfiguration<DriverActivationCode>
{
    public void Configure(EntityTypeBuilder<DriverActivationCode> b)
    {
        b.HasKey(x => x.DriverActivationCodeId);
        b.Property(x => x.CodeHash).IsRequired().HasMaxLength(64);
        b.HasIndex(x => x.CodeHash).IsUnique();
        b.HasIndex(x => x.DriverId);
        b.HasOne(x => x.Driver).WithMany().HasForeignKey(x => x.DriverId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class BusLocationPointConfiguration : IEntityTypeConfiguration<BusLocationPoint>
{
    public void Configure(EntityTypeBuilder<BusLocationPoint> b)
    {
        b.HasKey(x => x.BusLocationPointId);
        // A resend of the same fix (lost response, retry) never makes a second row.
        b.HasIndex(x => new { x.BusTripId, x.RecordedAt }).IsUnique();
        b.HasIndex(x => new { x.BusTripId, x.Flag, x.RecordedAt });
        b.HasIndex(x => new { x.BusId, x.RecordedAt });
        b.HasOne(x => x.Trip).WithMany().HasForeignKey(x => x.BusTripId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Bus).WithMany().HasForeignKey(x => x.BusId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class TripAlertConfiguration : IEntityTypeConfiguration<TripAlert>
{
    public void Configure(EntityTypeBuilder<TripAlert> b)
    {
        b.HasKey(x => x.TripAlertId);
        // One approach alert per trip, student and stop (GPS alerts have no student/stop: NULLs never collide).
        b.HasIndex(x => new { x.BusTripId, x.Kind, x.StudentId, x.RouteStopId }).IsUnique();
        b.HasOne(x => x.Trip).WithMany().HasForeignKey(x => x.BusTripId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class BusEmergencyConfiguration : IEntityTypeConfiguration<BusEmergency>
{
    public void Configure(EntityTypeBuilder<BusEmergency> b)
    {
        b.HasKey(x => x.BusEmergencyId);
        b.Property(x => x.Version).IsConcurrencyToken();
        b.Property(x => x.Description).HasMaxLength(1000);
        b.Property(x => x.Resolution).HasMaxLength(1000);
        b.Property(x => x.LocationSource).HasMaxLength(20);
        b.Property(x => x.ClientReportId).IsRequired().HasMaxLength(64);
        // A resend of the same report (lost response, retry) returns the original.
        b.HasIndex(x => new { x.DriverId, x.ClientReportId }).IsUnique();
        b.HasIndex(x => new { x.Status, x.ReceivedAt });
        b.HasOne(x => x.Driver).WithMany().HasForeignKey(x => x.DriverId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Bus).WithMany().HasForeignKey(x => x.BusId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Trip).WithMany().HasForeignKey(x => x.BusTripId).OnDelete(DeleteBehavior.Restrict);
    }
}
