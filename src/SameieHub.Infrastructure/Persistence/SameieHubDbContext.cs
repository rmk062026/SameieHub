using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using SameieHub.Domain;

namespace SameieHub.Infrastructure.Persistence;

public class SameieHubDbContext : DbContext
{
    public SameieHubDbContext(DbContextOptions<SameieHubDbContext> options)
        : base(options)
    {
    }

    public DbSet<HousingUnit> HousingUnits => Set<HousingUnit>();

    public DbSet<BoardCase> BoardCases => Set<BoardCase>();

    public DbSet<TaskItem> TaskItems => Set<TaskItem>();

    public DbSet<ChargingFacility> ChargingFacilities => Set<ChargingFacility>();

    public DbSet<FacilitySetup> FacilitySetups => Set<FacilitySetup>();

    public DbSet<ReadingRound> ReadingRounds => Set<ReadingRound>();

    public DbSet<ReadingRoundReading> ReadingRoundReadings => Set<ReadingRoundReading>();

    public DbSet<ReadingRoundMeter> ReadingRoundMeters => Set<ReadingRoundMeter>();

    public DbSet<PowerInvoice> PowerInvoices => Set<PowerInvoice>();

    public DbSet<PowerInvoiceLine> PowerInvoiceLines => Set<PowerInvoiceLine>();

    public DbSet<PowerInvoiceRevision> PowerInvoiceRevisions => Set<PowerInvoiceRevision>();

    public DbSet<EvCharger> EvChargers => Set<EvCharger>();

    public DbSet<Meter> Meters => Set<Meter>();

    public DbSet<MeterReading> MeterReadings => Set<MeterReading>();

    public DbSet<MeterReadingRevision> MeterReadingRevisions => Set<MeterReadingRevision>();

    public DbSet<MeterReplacement> MeterReplacements => Set<MeterReplacement>();

    public DbSet<MeterExternalId> MeterExternalIds => Set<MeterExternalId>();

    public DbSet<Meeting> Meetings => Set<Meeting>();

    public DbSet<AgendaItem> AgendaItems => Set<AgendaItem>();

    public DbSet<MeetingAttendee> MeetingAttendees => Set<MeetingAttendee>();

    public DbSet<MeetingDecision> MeetingDecisions => Set<MeetingDecision>();

    public DbSet<MeetingMinutesVersion> MeetingMinutesVersions => Set<MeetingMinutesVersion>();

    public DbSet<DecisionFollowUp> DecisionFollowUps => Set<DecisionFollowUp>();

    // SQLite stores DateTime as text without a time zone and EF Core reads it back as Unspecified.
    // Everything we store is UTC, so it is marked as UTC again when it is read.
    private static readonly ValueConverter<DateTime, DateTime> UtcDateTimeConverter =
        new(value => value, value => DateTime.SpecifyKind(value, DateTimeKind.Utc));

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var housingUnit = modelBuilder.Entity<HousingUnit>();

        housingUnit.HasKey(unit => unit.Id);
        housingUnit.Property(unit => unit.Address).IsRequired();
        housingUnit.Property(unit => unit.HousingType).HasConversion<string>();

        ConfigureBoardCase(modelBuilder);
        ConfigureTaskItem(modelBuilder);
        ConfigureCharging(modelBuilder);
        ConfigurePowerInvoices(modelBuilder);
        ConfigureMeetings(modelBuilder);
    }

    public const string OneFacilityConstraint = "CK_ChargingFacilities_OneFacility";
    public const string MeterKindConstraint = "CK_Meters_KindFields";
    public const string NonNegativeKwhConstraint = "CK_MeterReadings_NonNegativeKwh";
    public const string SetupCountConstraint = "CK_FacilitySetups_Count";
    public const string InvoicePeriodConstraint = "CK_PowerInvoices_Period";

    /// <summary>
    /// The charging tables. The rules the database enforces itself: one facility, one charger per housing unit,
    /// one main meter in service per facility, one sub meter in service per charger, one serial number among the meters
    /// in service, cabinet 1 to 99, no duplicate reading times for a meter, and restricted foreign keys everywhere
    /// (nothing is ever deleted by cascade).
    /// </summary>
    private static void ConfigureCharging(ModelBuilder modelBuilder)
    {
        var facility = modelBuilder.Entity<ChargingFacility>();
        facility.HasKey(entity => entity.Id);
        facility.Property(entity => entity.Name).IsRequired();
        facility.Property(entity => entity.CreatedAt).HasConversion(UtcDateTimeConverter);

        // Autoincrement ids start at 1 and are never reused, so a second facility would get Id 2 and is refused.
        facility.ToTable(table => table.HasCheckConstraint(OneFacilityConstraint, "\"Id\" = 1"));

        // Statements of the sub meter count are only ever added.
        var setup = modelBuilder.Entity<FacilitySetup>();
        setup.HasKey(entity => entity.Id);
        setup.Ignore(entity => entity.IsPhysicallyVerified);
        setup.Property(entity => entity.Reason).IsRequired();
        setup.Property(entity => entity.Source).HasConversion<string>();
        setup.Property(entity => entity.ValidFrom).HasConversion(UtcDateTimeConverter);
        setup.Property(entity => entity.ConfirmedAt).HasConversion(UtcDateTimeConverter);
        setup.Property(entity => entity.PhysicallyVerifiedAt).HasConversion(UtcDateTimeConverter);
        setup.HasOne<ChargingFacility>()
            .WithMany()
            .HasForeignKey(entity => entity.ChargingFacilityId)
            .OnDelete(DeleteBehavior.Restrict);
        setup.HasIndex(entity => new { entity.ChargingFacilityId, entity.ValidFrom });
        setup.ToTable(table => table.HasCheckConstraint(
            SetupCountConstraint, $"\"SubMeterCount\" BETWEEN 0 AND {FacilitySetup.MaxSubMeterCount}"));

        var charger = modelBuilder.Entity<EvCharger>();
        charger.HasKey(entity => entity.Id);
        charger.Property(entity => entity.Status).HasConversion<string>();
        charger.Property(entity => entity.CreatedAt).HasConversion(UtcDateTimeConverter);
        charger.Property(entity => entity.UpdatedAt).HasConversion(UtcDateTimeConverter);
        charger.HasOne<ChargingFacility>()
            .WithMany()
            .HasForeignKey(entity => entity.ChargingFacilityId)
            .OnDelete(DeleteBehavior.Restrict);
        charger.HasOne<HousingUnit>()
            .WithMany()
            .HasForeignKey(entity => entity.HousingUnitId)
            .OnDelete(DeleteBehavior.Restrict);
        charger.HasIndex(entity => entity.HousingUnitId).IsUnique();

        var meter = modelBuilder.Entity<Meter>();
        meter.HasKey(entity => entity.Id);
        meter.Property(entity => entity.Name).IsRequired();
        meter.Property(entity => entity.Kind).HasConversion<string>();
        meter.Property(entity => entity.CreatedAt).HasConversion(UtcDateTimeConverter);
        meter.Property(entity => entity.InstalledAt).HasConversion(UtcDateTimeConverter);
        meter.Property(entity => entity.RetiredAt).HasConversion(UtcDateTimeConverter);
        meter.Property(entity => entity.SerialNumber).UseCollation("NOCASE");
        meter.HasOne<ChargingFacility>()
            .WithMany()
            .HasForeignKey(entity => entity.ChargingFacilityId)
            .OnDelete(DeleteBehavior.Restrict);
        meter.HasOne<EvCharger>()
            .WithMany()
            .HasForeignKey(entity => entity.EvChargerId)
            .OnDelete(DeleteBehavior.Restrict);

        // Replaced meters keep their rows, so these rules apply to the meters in service.
        // SQLite allows many NULLs in a unique index, so the main meter (no charger) is not affected.
        meter.HasIndex(entity => entity.PublicId).IsUnique();
        meter.HasIndex(entity => entity.EvChargerId).IsUnique().HasFilter("\"RetiredAt\" IS NULL");
        meter.HasIndex(entity => entity.ChargingFacilityId).IsUnique().HasFilter("\"Kind\" = 'Main' AND \"RetiredAt\" IS NULL");
        meter.HasIndex(entity => entity.SerialNumber).IsUnique().HasFilter("\"RetiredAt\" IS NULL AND \"SerialNumber\" IS NOT NULL");
        meter.ToTable(table => table.HasCheckConstraint(
            MeterKindConstraint,
            "(\"Kind\" = 'Main' AND \"EvChargerId\" IS NULL AND \"CabinetNumber\" IS NULL) "
            + "OR (\"Kind\" = 'Sub' AND \"EvChargerId\" IS NOT NULL AND \"CabinetNumber\" IS NOT NULL AND \"CabinetNumber\" BETWEEN 1 AND 99)"));

        // Kwh is stored as exact TEXT by the SQLite provider, for example '1234.567', so no decimals are lost.
        var reading = modelBuilder.Entity<MeterReading>();
        reading.HasKey(entity => entity.Id);
        reading.Property(entity => entity.ReadAt).HasConversion(UtcDateTimeConverter);
        reading.Property(entity => entity.RegisteredAt).HasConversion(UtcDateTimeConverter);
        reading.Property(entity => entity.UpdatedAt).HasConversion(UtcDateTimeConverter);
        reading.HasOne<Meter>()
            .WithMany()
            .HasForeignKey(entity => entity.MeterId)
            .OnDelete(DeleteBehavior.Restrict);
        reading.Property(entity => entity.DeletedAt).HasConversion(UtcDateTimeConverter);
        reading.Ignore(entity => entity.IsDeleted);
        reading.HasIndex(entity => entity.PublicId).IsUnique();

        // A deleted reading keeps its row, but does not occupy its time.
        reading.HasIndex(entity => new { entity.MeterId, entity.ReadAt }).IsUnique().HasFilter("\"DeletedAt\" IS NULL");
        reading.ToTable(table => table.HasCheckConstraint(NonNegativeKwhConstraint, "CAST(\"Kwh\" AS REAL) >= 0"));

        // The restricted foreign key means a reading with history can never be removed.
        var revision = modelBuilder.Entity<MeterReadingRevision>();
        revision.HasKey(entity => entity.Id);
        revision.Property(entity => entity.ChangeKind).HasConversion<string>();
        revision.Property(entity => entity.Reason).IsRequired();
        revision.Property(entity => entity.ReadAt).HasConversion(UtcDateTimeConverter);
        revision.Property(entity => entity.ChangedAt).HasConversion(UtcDateTimeConverter);
        revision.HasOne<MeterReading>()
            .WithMany()
            .HasForeignKey(entity => entity.ReadingId)
            .OnDelete(DeleteBehavior.Restrict);
        revision.HasOne<Meter>()
            .WithMany()
            .HasForeignKey(entity => entity.MeterId)
            .OnDelete(DeleteBehavior.Restrict);
        revision.HasIndex(entity => new { entity.ReadingId, entity.RevisionNumber }).IsUnique();

        // A round is a record of its own. Its readings stay ordinary readings; they are tied to it by a link table, so no
        // existing table is changed. The restricted keys mean a reading that belongs to a round can never be removed.
        var round = modelBuilder.Entity<ReadingRound>();
        round.HasKey(entity => entity.Id);
        round.Ignore(entity => entity.IsDraft);
        round.Property(entity => entity.Status).HasConversion<string>();
        round.Property(entity => entity.ReadAt).HasConversion(UtcDateTimeConverter);
        round.Property(entity => entity.CreatedAt).HasConversion(UtcDateTimeConverter);
        round.Property(entity => entity.CheckedAt).HasConversion(UtcDateTimeConverter);
        round.Property(entity => entity.CompletedAt).HasConversion(UtcDateTimeConverter);
        round.Property(entity => entity.CancelledAt).HasConversion(UtcDateTimeConverter);
        round.HasOne<ChargingFacility>().WithMany().HasForeignKey(entity => entity.ChargingFacilityId).OnDelete(DeleteBehavior.Restrict);
        round.HasIndex(entity => entity.PublicId).IsUnique();

        // At most one open round, and one round that is not cancelled for each time. The rules check this first; these
        // indexes are what holds if two programs ever write at once.
        round.HasIndex(entity => entity.ChargingFacilityId).IsUnique().HasFilter("\"Status\" = 'Draft'");
        round.HasIndex(entity => new { entity.ChargingFacilityId, entity.ReadAt }).IsUnique().HasFilter("\"Status\" <> 'Cancelled'");

        var roundReading = modelBuilder.Entity<ReadingRoundReading>();
        roundReading.HasKey(entity => entity.Id);
        roundReading.Property(entity => entity.LinkedAt).HasConversion(UtcDateTimeConverter);
        roundReading.Property(entity => entity.ReleasedAt).HasConversion(UtcDateTimeConverter);
        roundReading.Property(entity => entity.Origin).HasConversion<string>().HasDefaultValue(ReadingRoundLinkOrigin.LinkedLater);
        roundReading.Ignore(entity => entity.IsActive);
        roundReading.HasOne<ReadingRound>().WithMany().HasForeignKey(entity => entity.ReadingRoundId).OnDelete(DeleteBehavior.Restrict);
        roundReading.HasOne<MeterReading>().WithMany().HasForeignKey(entity => entity.ReadingId).OnDelete(DeleteBehavior.Restrict);
        // A reading is in one round at a time. A released link is history and does not count.
        roundReading.HasIndex(entity => entity.ReadingId).IsUnique().HasFilter("\"ReleasedAt\" IS NULL");
        roundReading.HasIndex(entity => entity.ReadingRoundId);

        var roundMeter = modelBuilder.Entity<ReadingRoundMeter>();
        roundMeter.HasKey(entity => new { entity.ReadingRoundId, entity.MeterId });
        roundMeter.HasOne<ReadingRound>().WithMany().HasForeignKey(entity => entity.ReadingRoundId).OnDelete(DeleteBehavior.Restrict);
        roundMeter.HasOne<Meter>().WithMany().HasForeignKey(entity => entity.MeterId).OnDelete(DeleteBehavior.Restrict);

        var replacement = modelBuilder.Entity<MeterReplacement>();
        replacement.HasKey(entity => entity.Id);
        replacement.Property(entity => entity.Reason).IsRequired();
        replacement.Property(entity => entity.ReplacedAt).HasConversion(UtcDateTimeConverter);
        replacement.Property(entity => entity.RegisteredAt).HasConversion(UtcDateTimeConverter);
        replacement.Property(entity => entity.AnnulledAt).HasConversion(UtcDateTimeConverter);
        replacement.HasOne<Meter>().WithMany().HasForeignKey(entity => entity.OldMeterId).OnDelete(DeleteBehavior.Restrict);
        replacement.HasOne<Meter>().WithMany().HasForeignKey(entity => entity.NewMeterId).OnDelete(DeleteBehavior.Restrict);
        replacement.HasOne<MeterReading>().WithMany().HasForeignKey(entity => entity.EndReadingId).OnDelete(DeleteBehavior.Restrict);
        replacement.HasOne<MeterReading>().WithMany().HasForeignKey(entity => entity.StartReadingId).OnDelete(DeleteBehavior.Restrict);

        // A meter is replaced once, unless that replacement is annulled, and is the new meter of one replacement only.
        replacement.HasIndex(entity => entity.OldMeterId).IsUnique().HasFilter("\"AnnulledAt\" IS NULL");
        replacement.HasIndex(entity => entity.NewMeterId).IsUnique();

        var link = modelBuilder.Entity<MeterExternalId>();
        link.HasKey(entity => entity.Id);
        link.Property(entity => entity.Source).IsRequired().UseCollation("NOCASE");
        link.Property(entity => entity.ValidFrom).HasConversion(UtcDateTimeConverter);
        link.Property(entity => entity.ValidTo).HasConversion(UtcDateTimeConverter);
        link.Property(entity => entity.LinkedAt).HasConversion(UtcDateTimeConverter);
        link.Property(entity => entity.RemovedAt).HasConversion(UtcDateTimeConverter);
        link.HasOne<Meter>().WithMany().HasForeignKey(entity => entity.MeterId).OnDelete(DeleteBehavior.Restrict);

        // Overlapping periods are refused by MeterRegisterRules; the index stops the plainest case in the database too.
        link.HasIndex(entity => new { entity.Source, entity.ExternalId, entity.ValidFrom }).IsUnique().HasFilter("\"RemovedAt\" IS NULL");
    }

    /// <summary>
    /// The power invoice tables. They hold what the documents state and refer to nothing but the facility: no meter, reading or
    /// round. Amounts are exact TEXT like the kWh of a reading. Foreign keys are restricted, so an invoice with lines or history
    /// can never be removed. The lines are the current state; what they were is kept in the revisions.
    /// </summary>
    private static void ConfigurePowerInvoices(ModelBuilder modelBuilder)
    {
        var invoice = modelBuilder.Entity<PowerInvoice>();
        invoice.HasKey(entity => entity.Id);
        invoice.Ignore(entity => entity.HasPeriod);
        invoice.Property(entity => entity.Kind).HasConversion<string>();
        invoice.Property(entity => entity.Service).HasConversion<string>();
        invoice.Property(entity => entity.Status).HasConversion<string>();
        invoice.Property(entity => entity.LineAmountBasis).HasConversion<string>();
        invoice.Property(entity => entity.Supplier).IsRequired();
        invoice.Property(entity => entity.SupplierKey).IsRequired();
        invoice.Property(entity => entity.DocumentReference).IsRequired();
        invoice.Property(entity => entity.ReferenceKey).IsRequired();
        invoice.Property(entity => entity.CheckedAt).HasConversion(UtcDateTimeConverter);
        invoice.Property(entity => entity.InvalidatedAt).HasConversion(UtcDateTimeConverter);
        invoice.Property(entity => entity.CreatedAt).HasConversion(UtcDateTimeConverter);
        invoice.Property(entity => entity.UpdatedAt).HasConversion(UtcDateTimeConverter);
        invoice.HasOne<ChargingFacility>().WithMany().HasForeignKey(entity => entity.ChargingFacilityId).OnDelete(DeleteBehavior.Restrict);
        invoice.HasOne<PowerInvoice>().WithMany().HasForeignKey(entity => entity.CorrectsInvoiceId).OnDelete(DeleteBehavior.Restrict);
        invoice.HasMany(entity => entity.Lines).WithOne().HasForeignKey(line => line.PowerInvoiceId).OnDelete(DeleteBehavior.Restrict);
        invoice.Navigation(entity => entity.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
        invoice.HasIndex(entity => entity.PublicId).IsUnique();
        invoice.HasIndex(entity => new { entity.ChargingFacilityId, entity.InvoiceDate });

        // One document per supplier, reference and kind, unless the earlier one was made invalid. The rules check this first;
        // the index is what holds if two programs ever write at once.
        invoice.HasIndex(entity => new { entity.SupplierKey, entity.ReferenceKey, entity.Kind }).IsUnique().HasFilter("\"Status\" <> 'Invalid'");

        // Both dates of the period, or neither, and a period is missing only in a draft or an invalid invoice.
        invoice.ToTable(table => table.HasCheckConstraint(
            InvoicePeriodConstraint,
            "((\"PeriodFrom\" IS NULL) = (\"PeriodTo\" IS NULL)) AND (\"PeriodFrom\" IS NOT NULL OR \"Status\" IN ('Draft', 'Invalid'))"));

        var line = modelBuilder.Entity<PowerInvoiceLine>();
        line.HasKey(entity => entity.Id);
        line.Property(entity => entity.Description).IsRequired();
        line.Property(entity => entity.Kind).HasConversion<string>();
        line.Property(entity => entity.CostType).HasConversion<string>();
        line.Property(entity => entity.Unit).HasConversion<string>();
        line.HasIndex(entity => entity.PowerInvoiceId);

        var revision = modelBuilder.Entity<PowerInvoiceRevision>();
        revision.HasKey(entity => entity.Id);
        revision.Property(entity => entity.ChangeKind).HasConversion<string>();
        revision.Property(entity => entity.SnapshotJson).IsRequired();
        revision.Property(entity => entity.Reason).IsRequired();
        revision.Property(entity => entity.ChangedAt).HasConversion(UtcDateTimeConverter);
        revision.HasOne<PowerInvoice>().WithMany().HasForeignKey(entity => entity.PowerInvoiceId).OnDelete(DeleteBehavior.Restrict);
        revision.HasIndex(entity => new { entity.PowerInvoiceId, entity.RevisionNumber }).IsUnique();
    }

    /// <summary>
    /// The meeting tables. Foreign keys are restricted, so a board case used in a meeting cannot be deleted. The one exception is the
    /// follow-up link: deleting the task or the decision removes only the link between them.
    /// </summary>
    private static void ConfigureMeetings(ModelBuilder modelBuilder)
    {
        var meeting = modelBuilder.Entity<Meeting>();
        meeting.HasKey(entity => entity.Id);
        meeting.Ignore(entity => entity.CanBeEdited);
        meeting.Property(entity => entity.Title).IsRequired();
        meeting.Property(entity => entity.Type).HasConversion<string>();
        meeting.Property(entity => entity.Status).HasConversion<string>();
        meeting.Property(entity => entity.CreatedAt).HasConversion(UtcDateTimeConverter);
        meeting.Property(entity => entity.UpdatedAt).HasConversion(UtcDateTimeConverter);

        var item = modelBuilder.Entity<AgendaItem>();
        item.HasKey(entity => entity.Id);
        item.Property(entity => entity.Title).IsRequired();
        item.Property(entity => entity.Status).HasConversion<string>();
        item.HasOne<Meeting>().WithMany().HasForeignKey(entity => entity.MeetingId).OnDelete(DeleteBehavior.Restrict);
        item.HasOne<BoardCase>().WithMany().HasForeignKey(entity => entity.BoardCaseId).OnDelete(DeleteBehavior.Restrict);

        var attendee = modelBuilder.Entity<MeetingAttendee>();
        attendee.HasKey(entity => entity.Id);
        attendee.Property(entity => entity.Name).IsRequired();
        attendee.Property(entity => entity.Attendance).HasConversion<string>();
        attendee.HasOne<Meeting>().WithMany().HasForeignKey(entity => entity.MeetingId).OnDelete(DeleteBehavior.Restrict);

        var decision = modelBuilder.Entity<MeetingDecision>();
        decision.HasKey(entity => entity.Id);
        decision.Property(entity => entity.Proposal).IsRequired();
        decision.Property(entity => entity.Result).HasConversion<string>();
        decision.HasOne<AgendaItem>().WithMany().HasForeignKey(entity => entity.AgendaItemId).OnDelete(DeleteBehavior.Restrict);
        decision.HasOne<BoardCase>().WithMany().HasForeignKey(entity => entity.BoardCaseId).OnDelete(DeleteBehavior.Restrict);

        var version = modelBuilder.Entity<MeetingMinutesVersion>();
        version.HasKey(entity => entity.Id);
        version.Property(entity => entity.Content).IsRequired();
        version.Property(entity => entity.ApprovedAt).HasConversion(UtcDateTimeConverter);
        version.HasOne<Meeting>().WithMany().HasForeignKey(entity => entity.MeetingId).OnDelete(DeleteBehavior.Restrict);
        version.HasIndex(entity => new { entity.MeetingId, entity.VersionNumber }).IsUnique();

        var followUp = modelBuilder.Entity<DecisionFollowUp>();
        followUp.HasKey(entity => new { entity.MeetingDecisionId, entity.TaskItemId });
        followUp.HasIndex(entity => entity.TaskItemId).IsUnique();
        followUp.HasOne<MeetingDecision>().WithMany().HasForeignKey(entity => entity.MeetingDecisionId).OnDelete(DeleteBehavior.Cascade);
        followUp.HasOne<TaskItem>().WithMany().HasForeignKey(entity => entity.TaskItemId).OnDelete(DeleteBehavior.Cascade);
    }

    private static void ConfigureBoardCase(ModelBuilder modelBuilder)
    {
        var boardCase = modelBuilder.Entity<BoardCase>();

        boardCase.HasKey(entity => entity.Id);
        boardCase.Property(entity => entity.Title).IsRequired();
        boardCase.Property(entity => entity.Status).HasConversion<string>();
        boardCase.Property(entity => entity.Priority).HasConversion<string>();
        boardCase.Property(entity => entity.CreatedAt).HasConversion(UtcDateTimeConverter);
        boardCase.Property(entity => entity.UpdatedAt).HasConversion(UtcDateTimeConverter);

        // Restrict: a housing unit with board cases can never be deleted, and nothing is nulled or cascaded.
        boardCase.HasOne<HousingUnit>()
            .WithMany()
            .HasForeignKey(entity => entity.HousingUnitId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    private static void ConfigureTaskItem(ModelBuilder modelBuilder)
    {
        var task = modelBuilder.Entity<TaskItem>();

        task.HasKey(entity => entity.Id);
        task.Property(entity => entity.Title).IsRequired();
        task.Property(entity => entity.Category).HasConversion<string>();
        task.Property(entity => entity.Status).HasConversion<string>();
        task.Property(entity => entity.Priority).HasConversion<string>();
        task.Property(entity => entity.CreatedAt).HasConversion(UtcDateTimeConverter);
        task.Property(entity => entity.UpdatedAt).HasConversion(UtcDateTimeConverter);
        task.Property(entity => entity.CompletedAt).HasConversion(UtcDateTimeConverter);

        // Restrict on both: housing units and board cases that have tasks can never be deleted.
        task.HasOne<HousingUnit>()
            .WithMany()
            .HasForeignKey(entity => entity.HousingUnitId)
            .OnDelete(DeleteBehavior.Restrict);
        task.HasOne<BoardCase>()
            .WithMany()
            .HasForeignKey(entity => entity.BoardCaseId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
