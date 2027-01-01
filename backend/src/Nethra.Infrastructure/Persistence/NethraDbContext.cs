using Microsoft.EntityFrameworkCore;
using Nethra.Domain;
using Nethra.Domain.Entities;
using Npgsql;

namespace Nethra.Infrastructure.Persistence;

public class NethraDbContext(DbContextOptions<NethraDbContext> options) : DbContext(options)
{
    public DbSet<Network> Networks => Set<Network>();
    public DbSet<Agent> Agents => Set<Agent>();
    public DbSet<Device> Devices => Set<Device>();
    public DbSet<DeviceAddress> DeviceAddresses => Set<DeviceAddress>();
    public DbSet<DeviceEvent> DeviceEvents => Set<DeviceEvent>();
    public DbSet<Scan> Scans => Set<Scan>();
    public DbSet<DeviceObservation> DeviceObservations => Set<DeviceObservation>();
    public DbSet<Alert> Alerts => Set<Alert>();
    public DbSet<ConnectionSample> ConnectionSamples => Set<ConnectionSample>();
    public DbSet<Outage> Outages => Set<Outage>();
    public DbSet<SpeedTest> SpeedTests => Set<SpeedTest>();
    public DbSet<Settings> Settings => Set<Settings>();

    public Task<Settings> GetSettingsAsync(CancellationToken ct) => Settings.AsNoTracking().SingleAsync(ct);

    public Task<Network?> GetActiveNetworkAsync(CancellationToken ct) =>
        Networks.AsNoTracking().SingleOrDefaultAsync(n => n.IsActive, ct);

    /// <summary>
    /// Loads a scan and locks its row until the transaction ends. Every scan status change except the
    /// claim goes through this lock, so results, completion, cancellation and lease expiry cannot overlap.
    /// </summary>
    public async Task<Scan?> LockScanAsync(Guid id, CancellationToken ct) =>
        (await Scans.FromSql($"""SELECT * FROM "Scans" WHERE "Id" = {id} FOR UPDATE""").ToListAsync(ct)).SingleOrDefault();

    /// <summary>Saves a new scan. Returns false when the network already has an active one.</summary>
    public async Task<bool> TryAddScanAsync(Scan scan, CancellationToken ct)
    {
        Scans.Add(scan);
        try
        {
            await SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            Entry(scan).State = EntityState.Detached;
            return false;
        }
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<Enum>().HaveConversion<string>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Network>().HasIndex(n => n.IsActive).IsUnique().HasFilter("\"IsActive\"");
        modelBuilder.Entity<Network>().HasIndex(n => n.GatewayMac);
        modelBuilder.Entity<Network>().Ignore(n => n.IsGatewayAccepted);

        modelBuilder.Entity<Agent>(agent =>
        {
            agent.HasIndex(a => a.Name).IsUnique();
            agent.HasOne<Network>().WithMany().HasForeignKey(a => a.NetworkId);
        });

        modelBuilder.Entity<Device>(device =>
        {
            device.HasIndex(d => new { d.NetworkId, d.MacAddress }).IsUnique();
            device.HasOne<Network>().WithMany().HasForeignKey(d => d.NetworkId);
            device.HasMany(d => d.Addresses).WithOne().HasForeignKey(a => a.DeviceId);
            device.HasMany(d => d.Events).WithOne(e => e.Device).HasForeignKey(e => e.DeviceId);
        });

        modelBuilder.Entity<DeviceEvent>(deviceEvent =>
        {
            deviceEvent.HasIndex(e => new { e.DeviceId, e.OccurredAt });
            deviceEvent.HasIndex(e => e.OccurredAt);
        });

        modelBuilder.Entity<Scan>(scan =>
        {
            scan.Ignore(s => s.IsActive);
            scan.Ignore(s => s.IsDiscovery);
            scan.HasIndex(s => new { s.NetworkId, s.CreatedAt });
            scan.HasIndex(s => s.NetworkId, "IX_Scans_OneActivePerNetwork").IsUnique()
                .HasFilter("\"Status\" IN ('Pending', 'Running')");
            scan.HasOne<Network>().WithMany().HasForeignKey(s => s.NetworkId);
            scan.HasOne<Device>().WithMany().HasForeignKey(s => s.TargetDeviceId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<DeviceObservation>(observation =>
        {
            observation.HasKey(o => new { o.ScanId, o.DeviceId });
            observation.HasIndex(o => o.ObservedAt);
            observation.HasOne<Scan>().WithMany().HasForeignKey(o => o.ScanId);
            observation.HasOne<Device>().WithMany().HasForeignKey(o => o.DeviceId);
        });

        modelBuilder.Entity<Alert>(alert =>
        {
            alert.HasIndex(a => new { a.DeviceId, a.CreatedAt });
            alert.HasIndex(a => a.CreatedAt);
            alert.HasOne<Network>().WithMany().HasForeignKey(a => a.NetworkId);
            alert.HasOne(a => a.Device).WithMany().HasForeignKey(a => a.DeviceId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ConnectionSample>(sample =>
        {
            sample.HasKey(s => new { s.NetworkId, s.MeasuredAt });
            sample.Ignore(s => s.Failure);
            sample.HasOne<Network>().WithMany().HasForeignKey(s => s.NetworkId);
        });

        modelBuilder.Entity<Outage>(outage =>
        {
            outage.HasIndex(o => new { o.NetworkId, o.StartedAt });
            outage.HasOne<Network>().WithMany().HasForeignKey(o => o.NetworkId);
        });

        modelBuilder.Entity<SpeedTest>(speedTest =>
        {
            speedTest.HasKey(t => t.ScanId);
            speedTest.HasOne<Scan>().WithOne().HasForeignKey<SpeedTest>(t => t.ScanId);
        });

        // Ids are created in code. Without this, EF takes a child that already has an id for an existing row.
        foreach (var entity in modelBuilder.Model.GetEntityTypes())
            entity.FindPrimaryKey()!.Properties[0].ValueGenerated = Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.Never;
    }
}
