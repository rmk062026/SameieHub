using SameieHub.Domain;

namespace SameieHub.Tests.Infrastructure;

/// <summary>Fictional data in every module, including values that must survive a backup and a restore exactly.</summary>
internal static class DatabaseTestData
{
    public const string OwnerName = "Fiktiv Eier";
    public const string OwnerPhone = "+47 000 00 999";
    public const string OwnerEmail = "fiktiv.eier@example.com";
    public const string AssignedTo = "Fiktiv Ansvarlig";

    public static async Task FillAllModulesAsync(SqliteTestDatabase database)
    {
        var unit = await database.Service.RegisterAsync(new HousingUnitDetails
        {
            Address = "Fiktivdalen 10A",
            UnitNumber = "10A",
            SectionNumber = 1,
            HousingType = HousingType.Duplex,
            AreaSquareMeters = 118.5m,
            OwnerName = OwnerName,
            OwnerPhoneNumber = OwnerPhone,
            OwnerEmail = OwnerEmail,
            Notes = "Æøå i merknaden"
        });
        var boardCase = await database.BoardCases.RegisterAsync(new BoardCaseDetails { Title = "Sak med vedtak", HousingUnitId = unit.Id });
        await database.BoardCases.RegisterDecisionAsync(boardCase.Id, "Vedtatt av styret", new DateOnly(2026, 11, 10));
        await database.Tasks.RegisterAsync(new TaskItemDetails { Title = "Oppgave", HousingUnitId = unit.Id, BoardCaseId = boardCase.Id, AssignedTo = AssignedTo });

        var meeting = await database.Meetings.RegisterAsync(new MeetingDetails { Title = "Styremøte", Date = new DateOnly(2026, 11, 10), StartTime = new TimeOnly(18, 0) });
        var item = await database.Meetings.AddAgendaItemAsync(meeting.Id, new AgendaItemDetails { Title = "Sak", BoardCaseId = boardCase.Id });
        var decision = await database.Meetings.AddDecisionAsync(item.Id, new MeetingDecisionDetails { Proposal = "Vedta", Result = DecisionResult.Adopted, VotesFor = 2 });
        await database.Meetings.AddAttendeeAsync(meeting.Id, new MeetingAttendeeDetails { Name = "Test Deltaker", Attendance = AttendanceStatus.Present, HasVotingRight = true });
        await database.Meetings.ChangeStatusAsync(meeting.Id, MeetingStatus.Held);
        await database.Meetings.ChangeStatusAsync(meeting.Id, MeetingStatus.Approved);
        await database.Meetings.CreateFollowUpAsync(decision.Id, new TaskItemDetails { Title = "Følg opp vedtaket" });

        var setup = await ChargingSetup.CreateAsync(database);
        await database.Charging.RegisterReadingSetAsync(setup.Set(60, 0m, ChargingSetup.Same(0m)));
        await database.Charging.RegisterReadingSetAsync(setup.Set(30, 0.001m, ChargingSetup.Same(0.001m)));
        await database.Charging.RegisterReadingSetAsync(setup.Set(1, 12345.678m, ChargingSetup.Same(1234.5m)));

        // One corrected and one deleted reading, so the history is part of every comparison.
        var main = await database.Charging.GetReadingsAsync(setup.MainMeter.Id);
        await database.Charging.CorrectReadingAsync(main[^1].Id, new MeterReadingDetails { ReadAt = main[^1].ReadAt, Kwh = 12345.678901m }, "Fiktiv retting");
        var sub = await database.Charging.GetReadingsAsync(setup.SubMeters[0].Id);
        await database.Charging.DeleteReadingAsync(sub[^1].Id, "Fiktiv sletting");

        // One replaced meter with serial numbers and a link that follows it.
        var old = setup.SubMeters[1];
        await database.MeterRegister.ChangePhysicalDetailsAsync(old.Id, "FIKTIV-1", null);
        await database.MeterRegister.LinkExternalIdAsync(
            old.Id, "Ladeavlesning", new Guid("11111111-2222-3333-4444-555555555555"), ChargingSetup.At(90));
        await database.MeterRegister.ReplaceMeterAsync(
            old.Id,
            new MeterReplacementDetails
            {
                ReplacedAt = ChargingSetup.At(0),
                Reason = "Fiktivt bytte",
                NewSerialNumber = "FIKTIV-2",
                OldEndNotRead = true,
                NewStartNotRead = true
            });
    }
}
