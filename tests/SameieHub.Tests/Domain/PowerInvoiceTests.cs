using SameieHub.Domain;
using SameieHub.Tests.Fakes;
using static SameieHub.Tests.Domain.PowerInvoiceExamples;

namespace SameieHub.Tests.Domain;

/// <summary>The rules for power invoices, with the repository held in a fake. Storage and concurrency are tested against SQLite.</summary>
public class PowerInvoiceTests
{
    private readonly ManualTimeProvider _clock = new(new DateTime(2026, 12, 10, 9, 0, 0, DateTimeKind.Utc));
    private readonly PowerInvoiceService _invoices;
    private readonly ChargingService _charging;

    public PowerInvoiceTests()
    {
        var meters = new FakeMeterRepository();
        var facility = new FakeChargingFacilityRepository(meters);
        _charging = new ChargingService(facility, new FakeEvChargerRepository(meters), meters, new FakeMeterReadingRepository(), new FakeHousingUnitRepository(), _clock);
        _invoices = new PowerInvoiceService(new FakePowerInvoiceRepository(), facility, _clock);
    }

    private async Task<PowerInvoice> RegisterAsync(PowerInvoiceInput input)
    {
        if (await _charging.GetFacilityAsync() == null)
        {
            await _charging.SetUpFacilityAsync("Ladeanlegg");
        }

        return await _invoices.RegisterAsync(input);
    }

    private async Task<PowerInvoiceReview> ReviewAsync(PowerInvoice invoice) => (await _invoices.GetInvoiceAsync(invoice.Id))!;

    private static async Task<PowerInvoiceProblem> ProblemOfAsync(Func<Task> action)
    {
        return (await Assert.ThrowsAsync<PowerInvoiceException>(action)).Problem;
    }

    private static async Task<string?> ParameterOfAsync(Func<Task> action)
    {
        return (await Assert.ThrowsAsync<ArgumentException>(action)).ParamName;
    }

    // The two made-up invoices

    [Fact]
    public async Task TheGridInvoice_IsStoredWithEveryFieldAndLine()
    {
        var invoice = await RegisterAsync(GridInvoice());

        var review = await ReviewAsync(invoice);
        var stored = review.Invoice;

        Assert.Equal(InvoiceStatus.Registered, stored.Status);
        Assert.Equal((GridSupplier, GridReference, InvoiceKind.Invoice, InvoiceServiceKind.Grid), (stored.Supplier, stored.DocumentReference, stored.Kind, stored.Service));
        Assert.Equal((new DateOnly(2026, 12, 2), new DateOnly(2026, 12, 16)), (stored.InvoiceDate, stored.DueDate));
        Assert.Equal((new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30)), (stored.PeriodFrom, stored.PeriodTo));
        Assert.Equal((808.00m, 25m, 202.00m, 1010.00m), (stored.TotalExVat, stored.VatRate, stored.VatTotal, stored.TotalInclVat));
        Assert.Equal((LineAmountBasis.ExVat, 1200m), (stored.LineAmountBasis, stored.BilledKwh));
        Assert.Equal(["Energiledd dag", "Energiledd natt/helg", "Kapasitetsledd", "Forbruksavgift"], stored.Lines.Select(line => line.Description));
        Assert.Equal([256.00m, 88.00m, 350.00m, 114.00m], stored.Lines.Select(line => line.Amount));
        Assert.Equal([0.32m, 0.22m, 350.00m, 0.095m], stored.Lines.Select(line => line.UnitPrice!.Value));
        Assert.Equal([InvoiceCostType.Variable, InvoiceCostType.Variable, InvoiceCostType.Fixed, InvoiceCostType.Variable], stored.Lines.Select(line => line.CostType));
        Assert.Equal(InvoiceLineUnit.Month, stored.Lines[2].Unit);
        Assert.Equal([1, 2, 3, 4], stored.Lines.Select(line => line.SortOrder));
        Assert.Empty(review.Discrepancies);
        Assert.Empty(review.CheckBlockers);
    }

    [Fact]
    public async Task TheSupplyInvoice_IsStoredWithNoDiscrepancy_AndALineWithoutQuantityOrPrice()
    {
        var invoice = await RegisterAsync(SupplyInvoice());

        var review = await ReviewAsync(invoice);

        Assert.Equal((1141.25m, 913.00m, 228.25m), (review.Invoice.TotalInclVat, review.Invoice.TotalExVat, review.Invoice.VatTotal));
        Assert.Equal([864.00m, 49.00m], review.Invoice.Lines.Select(line => line.Amount));
        Assert.Null(review.Invoice.Lines[1].Quantity);
        Assert.Null(review.Invoice.Lines[1].UnitPrice);
        Assert.Equal(InvoiceLineUnit.NotStated, review.Invoice.Lines[1].Unit);
        Assert.Empty(review.Discrepancies);
    }

    [Fact]
    public async Task StrømAndGridRent_ForTheSamePeriodAndTheSameKwh_AreNeitherDuplicatesNorSimilar()
    {
        var grid = await RegisterAsync(GridInvoice());
        var supply = await RegisterAsync(SupplyInvoice());

        foreach (var invoice in new[] { grid, supply })
        {
            var review = await ReviewAsync(invoice);
            Assert.Empty(review.Warnings);
            Assert.Empty(review.SimilarInvoiceIds);
        }
    }

    [Fact]
    public async Task TheKwhOfTheLines_AreNeverAddedUpOrComparedWithTheKwhOfTheInvoice()
    {
        var grid = await RegisterAsync(GridInvoice());
        var supply = await RegisterAsync(SupplyInvoice());

        var gridReview = await ReviewAsync(grid);
        var supplyReview = await ReviewAsync(supply);

        // 800 + 400 + 1200 = 2400 kWh on the lines of the grid invoice, and 1200 + 1200 on the two invoices: neither is a problem.
        Assert.Equal(2400m, gridReview.Invoice.Lines.Where(line => line.Unit == InvoiceLineUnit.Kwh).Sum(line => line.Quantity!.Value));
        Assert.Equal(1200m, gridReview.Invoice.BilledKwh);
        Assert.Equal(1200m, supplyReview.Invoice.BilledKwh);
        Assert.Empty(gridReview.Discrepancies);
        Assert.Empty(gridReview.Warnings);
    }

    // With and without lines, and the optional VAT fields

    [Fact]
    public async Task AnInvoiceWithOnlyATotal_CanBeRegisteredAndChecked()
    {
        var invoice = await RegisterAsync(TotalOnly());

        var review = await ReviewAsync(invoice);

        Assert.Equal(InvoiceStatus.Registered, review.Invoice.Status);
        Assert.Empty(review.Invoice.Lines);
        Assert.Null(review.Invoice.TotalExVat);
        Assert.Null(review.Invoice.VatTotal);
        Assert.Null(review.Invoice.VatRate);
        Assert.Null(review.Invoice.BilledKwh);
        Assert.Empty(review.Discrepancies);

        await _invoices.MarkCheckedAsync(invoice.Id, invoice.Revision, null);

        Assert.Equal(InvoiceStatus.Checked, (await ReviewAsync(invoice)).Invoice.Status);
    }

    [Fact]
    public async Task MissingVat_IsNeverCalculatedOrGuessed()
    {
        var input = TotalOnly() with { TotalExVat = 400.00m };

        var invoice = await RegisterAsync(input);

        var stored = (await ReviewAsync(invoice)).Invoice;
        Assert.Equal(400.00m, stored.TotalExVat);
        Assert.Null(stored.VatTotal);
        Assert.Null(stored.VatRate);
    }

    [Fact]
    public async Task AnInvoiceWithSeveralVatRates_IsRegisteredWithTheTotalVatAndNoRate()
    {
        var input = TotalOnly() with { TotalExVat = 400.00m, VatTotal = 100.00m, TotalInclVat = 500.00m, VatRate = null };

        var invoice = await RegisterAsync(input);

        var review = await ReviewAsync(invoice);
        Assert.Null(review.Invoice.VatRate);
        Assert.Empty(review.Discrepancies);
    }

    // Credit notes, negative amounts and corrections

    [Fact]
    public async Task ACreditNote_WithNegativeAmountsAndKwh_IsValid_AndOnlyWarnsAboutTheSign()
    {
        var invoice = await RegisterAsync(CreditNote());

        var review = await ReviewAsync(invoice);

        Assert.Equal((InvoiceStatus.Registered, -250.00m, -100m), (review.Invoice.Status, review.Invoice.TotalInclVat, review.Invoice.BilledKwh));
        Assert.Equal([InvoiceWarning.NegativeAmount, InvoiceWarning.NegativeKwh], review.Warnings);
        Assert.Empty(review.Discrepancies);
    }

    [Fact]
    public async Task ASupportLine_WithANegativeAmount_IsPartOfTheSum()
    {
        var input = SupplyInvoice() with
        {
            TotalExVat = 800.00m,
            VatTotal = 200.00m,
            TotalInclVat = 1000.00m,
            Lines = [.. SupplyInvoice().Lines, new PowerInvoiceLineInput("Strømstøtte", -113.00m, InvoiceLineKind.Support)]
        };

        var invoice = await RegisterAsync(input);

        Assert.Empty((await ReviewAsync(invoice)).Discrepancies);
    }

    [Fact]
    public async Task ACreditNote_WithTheReferenceOfAnInvoice_IsNotADuplicate()
    {
        await RegisterAsync(SupplyInvoice());
        var credit = CreditNote() with { DocumentReference = SupplyReference };

        var note = await RegisterAsync(credit);

        Assert.Equal(InvoiceKind.CreditNote, note.Kind);
    }

    [Fact]
    public async Task ACorrectionInvoice_CanPointToTheInvoiceItCorrects_OrToATextWhenTheOriginalIsNotRegistered()
    {
        var original = await RegisterAsync(SupplyInvoice());

        var correction = await RegisterAsync(TotalOnly() with { DocumentReference = "TEST-RETT-001", CorrectsInvoiceId = original.Id });
        var unregistered = await RegisterAsync(TotalOnly() with { DocumentReference = "TEST-RETT-002", CorrectsReferenceText = "TEST-GAMMEL-77" });

        Assert.Equal(original.Id, correction.CorrectsInvoiceId);
        Assert.Equal("TEST-GAMMEL-77", unregistered.CorrectsReferenceText);
    }

    [Fact]
    public async Task ACorrectionOfAnInvoiceThatDoesNotExist_IsRefused()
    {
        await RegisterAsync(SupplyInvoice());

        Assert.Equal(PowerInvoiceProblem.CorrectedInvoiceNotFound,
            await ProblemOfAsync(() => _invoices.RegisterAsync(TotalOnly() with { CorrectsInvoiceId = 999 })));
    }

    [Fact]
    public async Task AnInvoice_CannotCorrectItself()
    {
        var invoice = await RegisterAsync(TotalOnly());

        Assert.Equal(PowerInvoiceProblem.CorrectsItself,
            await ProblemOfAsync(() => _invoices.CorrectAsync(invoice.Id, invoice.Revision, TotalOnly() with { CorrectsInvoiceId = invoice.Id }, "Feil")));
    }

    // Duplicates

    [Theory]
    [InlineData("TESTKRAFT AS", "test-kraft-2026-011")]
    [InlineData("  testkraft   as ", " TEST-KRAFT-2026-011 ")]
    public async Task TheSameSupplierAndReference_EvenWithOtherCaseAndSpaces_IsADuplicate(string supplier, string reference)
    {
        await RegisterAsync(SupplyInvoice());

        Assert.Equal(PowerInvoiceProblem.Duplicate,
            await ProblemOfAsync(() => _invoices.RegisterAsync(SupplyInvoice() with { Supplier = supplier, DocumentReference = reference })));
    }

    [Fact]
    public async Task AnotherSupplierWithTheSameReference_IsNotADuplicate()
    {
        await RegisterAsync(SupplyInvoice());

        var other = await RegisterAsync(SupplyInvoice() with { Supplier = GridSupplier });

        Assert.Equal(GridSupplier, other.Supplier);
    }

    [Fact]
    public async Task AnInvalidInvoice_NoLongerBlocksItsReference()
    {
        var first = await RegisterAsync(SupplyInvoice());
        await _invoices.InvalidateAsync(first.Id, first.Revision, "Registrert ved en feil");

        var again = await RegisterAsync(SupplyInvoice());

        Assert.NotEqual(first.Id, again.Id);
    }

    [Fact]
    public async Task ChangingAnInvoice_ToTheReferenceOfAnother_IsADuplicate_ButKeepingItsOwnIsNot()
    {
        var supply = await RegisterAsync(SupplyInvoice());
        var other = await RegisterAsync(TotalOnly());

        Assert.Equal(PowerInvoiceProblem.Duplicate,
            await ProblemOfAsync(() => _invoices.CorrectAsync(other.Id, other.Revision, TotalOnly() with { DocumentReference = SupplyReference }, "Rettet")));
        var kept = await _invoices.CorrectAsync(supply.Id, supply.Revision, SupplyInvoice() with { Notes = "Ny merknad" }, "Merknad");
        Assert.Equal("Ny merknad", kept.Notes);
    }

    [Fact]
    public async Task AnotherReferenceWithTheSameSupplierPeriodAndTotal_GivesAWarningOnly()
    {
        var first = await RegisterAsync(TotalOnly());

        var second = await RegisterAsync(TotalOnly() with { DocumentReference = "TEST-ENKEL-002" });

        var review = await ReviewAsync(second);
        Assert.Equal([InvoiceWarning.SimilarInvoice], review.Warnings);
        Assert.Equal([first.Id], review.SimilarInvoiceIds);
    }

    [Fact]
    public async Task OverlappingPeriods_OfDifferentInvoices_AreNormal()
    {
        await RegisterAsync(TotalOnly());

        var overlapping = await RegisterAsync(TotalOnly() with { DocumentReference = "TEST-ENKEL-003", PeriodFrom = new DateOnly(2026, 10, 15), PeriodTo = new DateOnly(2026, 11, 15), TotalInclVat = 123.45m });

        Assert.Empty((await ReviewAsync(overlapping)).Warnings);
    }

    // Drafts without a period

    [Fact]
    public async Task ADocumentWithoutAPeriod_IsStoredAsADraft_AndCannotBeChecked()
    {
        var draft = await RegisterAsync(TotalOnly() with { PeriodFrom = null, PeriodTo = null });

        var review = await ReviewAsync(draft);

        Assert.Equal(InvoiceStatus.Draft, review.Invoice.Status);
        Assert.Contains(InvoiceWarning.PeriodMissing, review.Warnings);
        Assert.Contains(PowerInvoiceProblem.PeriodMissing, review.CheckBlockers);
        Assert.Equal(PowerInvoiceProblem.PeriodMissing, await ProblemOfAsync(() => _invoices.MarkCheckedAsync(draft.Id, draft.Revision, null)));
    }

    [Fact]
    public async Task ADraft_BecomesRegistered_WhenThePeriodIsStated_AndCanThenBeChecked()
    {
        var draft = await RegisterAsync(TotalOnly() with { PeriodFrom = null, PeriodTo = null });

        var corrected = await _invoices.CorrectAsync(draft.Id, draft.Revision, TotalOnly(), "Perioden er avklart");
        await _invoices.MarkCheckedAsync(corrected.Id, corrected.Revision, "Fiktiv Kontrollør");

        var stored = (await ReviewAsync(draft)).Invoice;
        Assert.Equal((InvoiceStatus.Checked, "Fiktiv Kontrollør"), (stored.Status, stored.CheckedBy));
        Assert.Equal(_clock.GetUtcNow().UtcDateTime, stored.CheckedAt);
    }

    [Fact]
    public async Task ADraft_CanStayADraft_WhenItIsChangedWithoutAPeriod()
    {
        var draft = await RegisterAsync(TotalOnly() with { PeriodFrom = null, PeriodTo = null });

        var changed = await _invoices.CorrectAsync(draft.Id, draft.Revision, TotalOnly() with { PeriodFrom = null, PeriodTo = null, Notes = "Venter på leverandøren" }, "Merknad");

        Assert.Equal(InvoiceStatus.Draft, changed.Status);
    }

    [Fact]
    public async Task ARegisteredInvoice_CannotLoseItsPeriod()
    {
        var invoice = await RegisterAsync(TotalOnly());

        Assert.Equal(PowerInvoiceProblem.PeriodCannotBeRemoved,
            await ProblemOfAsync(() => _invoices.CorrectAsync(invoice.Id, invoice.Revision, TotalOnly() with { PeriodFrom = null, PeriodTo = null }, "Fjernet")));
        Assert.Equal(InvoiceStatus.Registered, (await ReviewAsync(invoice)).Invoice.Status);
    }

    [Fact]
    public async Task OnlyOneOfThePeriodDates_IsRefused()
    {
        Assert.Equal("PeriodTo", await ParameterOfAsync(() => RegisterAsync(TotalOnly() with { PeriodTo = null })));
        Assert.Equal("PeriodFrom", await ParameterOfAsync(() => _invoices.RegisterAsync(TotalOnly() with { PeriodFrom = null })));
    }

    // Status transitions

    [Fact]
    public async Task CheckingAnInvoice_RecordsTheTime_AndTheNameIsOptional()
    {
        var invoice = await RegisterAsync(SupplyInvoice());

        await _invoices.MarkCheckedAsync(invoice.Id, invoice.Revision, "  ");

        var stored = (await ReviewAsync(invoice)).Invoice;
        Assert.Equal((InvoiceStatus.Checked, null), (stored.Status, stored.CheckedBy));
        Assert.Equal(_clock.GetUtcNow().UtcDateTime, stored.CheckedAt);
    }

    [Fact]
    public async Task AnInvoice_CannotBeCheckedTwice()
    {
        var invoice = await RegisterAsync(SupplyInvoice());
        await _invoices.MarkCheckedAsync(invoice.Id, invoice.Revision, null);
        var revision = (await ReviewAsync(invoice)).Invoice.Revision;

        Assert.Equal(PowerInvoiceProblem.AlreadyChecked, await ProblemOfAsync(() => _invoices.MarkCheckedAsync(invoice.Id, revision, null)));
    }

    [Fact]
    public async Task ChangingACheckedInvoice_MakesItRegisteredAgain_AndClearsTheCheck()
    {
        var invoice = await RegisterAsync(SupplyInvoice());
        await _invoices.MarkCheckedAsync(invoice.Id, invoice.Revision, "Fiktiv Kontrollør");
        var checkedInvoice = (await ReviewAsync(invoice)).Invoice;

        var changed = await _invoices.CorrectAsync(invoice.Id, checkedInvoice.Revision, SupplyInvoice() with { Notes = "Endret" }, "Rettet etter kontroll");

        Assert.Equal((InvoiceStatus.Registered, null, null), (changed.Status, changed.CheckedAt, changed.CheckedBy));
    }

    [Fact]
    public async Task AnInvalidInvoice_CannotBeChangedCheckedOrInvalidatedAgain()
    {
        var invoice = await RegisterAsync(SupplyInvoice());
        await _invoices.InvalidateAsync(invoice.Id, invoice.Revision, "Feil faktura");
        var revision = (await ReviewAsync(invoice)).Invoice.Revision;

        Assert.Equal(PowerInvoiceProblem.InvoiceIsInvalid, await ProblemOfAsync(() => _invoices.CorrectAsync(invoice.Id, revision, SupplyInvoice(), "Retting")));
        Assert.Equal(PowerInvoiceProblem.InvoiceIsInvalid, await ProblemOfAsync(() => _invoices.MarkCheckedAsync(invoice.Id, revision, null)));
        Assert.Equal(PowerInvoiceProblem.InvoiceIsInvalid, await ProblemOfAsync(() => _invoices.InvalidateAsync(invoice.Id, revision, "Igjen")));
    }

    [Fact]
    public async Task InvalidatingAnInvoice_NeedsAReason_AndKeepsTheInvoice()
    {
        var invoice = await RegisterAsync(SupplyInvoice());

        Assert.Equal("Reason", await ParameterOfAsync(() => _invoices.InvalidateAsync(invoice.Id, invoice.Revision, " ")));
        await _invoices.InvalidateAsync(invoice.Id, invoice.Revision, "Feil faktura");

        var review = await ReviewAsync(invoice);
        Assert.Equal((InvoiceStatus.Invalid, "Feil faktura"), (review.Invoice.Status, review.Invoice.InvalidReason));
        Assert.Equal(2, review.Invoice.Lines.Count);
        Assert.Single(review.Revisions);
        Assert.Equal(InvoiceChangeKind.Invalidated, review.Revisions[0].ChangeKind);
    }

    [Fact]
    public async Task ADraftCanBeInvalidated()
    {
        var draft = await RegisterAsync(TotalOnly() with { PeriodFrom = null, PeriodTo = null });

        await _invoices.InvalidateAsync(draft.Id, draft.Revision, "Ikke aktuell");

        Assert.Equal(InvoiceStatus.Invalid, (await ReviewAsync(draft)).Invoice.Status);
    }

    // History

    [Fact]
    public async Task EveryChange_KeepsTheEarlierValuesAndTheReason_OldestFirst()
    {
        var invoice = await RegisterAsync(GridInvoice());
        var second = await _invoices.CorrectAsync(invoice.Id, invoice.Revision, GridInvoice() with { TotalInclVat = 1010.50m, DiscrepancyNote = "Øresavrunding" }, "Ny total");
        await _invoices.CorrectAsync(invoice.Id, second.Revision, GridInvoice() with { BilledKwh = 1201.5m }, "Ny kWh");

        var review = await ReviewAsync(invoice);

        Assert.Equal([1, 2], review.Revisions.Select(revision => revision.RevisionNumber));
        Assert.Equal(["Ny total", "Ny kWh"], review.Revisions.Select(revision => revision.Reason));
        Assert.All(review.Revisions, revision => Assert.Equal(InvoiceChangeKind.Corrected, revision.ChangeKind));
        var first = review.Revisions[0].ReadSnapshot();
        Assert.Equal((1010.00m, 1200m, 4), (first.TotalInclVat, first.BilledKwh, first.Lines.Count));
        Assert.Equal(0.095m, first.Lines[3].UnitPrice);
        var next = review.Revisions[1].ReadSnapshot();
        Assert.Equal((1010.50m, "Øresavrunding"), (next.TotalInclVat, next.DiscrepancyNote));
        Assert.Equal(1201.5m, review.Invoice.BilledKwh);
    }

    [Fact]
    public async Task ACheck_LeavesNoRevisionOfItsOwn_ButItsTimeAndNameSurviveTheNextChange()
    {
        var invoice = await RegisterAsync(GridInvoice() with { Lines = [.. GridInvoice().Lines.Take(3)], DiscrepancyNote = "Forbruksavgiften er ikke spesifisert" });
        var registeredRevision = invoice.Revision;
        await _invoices.MarkCheckedAsync(invoice.Id, registeredRevision, "Fiktiv Kontrollør");
        var checkedReview = await ReviewAsync(invoice);
        Assert.Empty(checkedReview.Revisions);
        Assert.Equal(registeredRevision + 1, checkedReview.Invoice.Revision);

        var checkedRevision = checkedReview.Invoice.Revision;
        await _invoices.CorrectAsync(invoice.Id, checkedRevision, GridInvoice() with { Notes = "Endret" }, "Rettet etter kontroll");

        var before = Assert.Single((await ReviewAsync(invoice)).Revisions).ReadSnapshot();
        Assert.Equal((InvoiceStatus.Checked, "Fiktiv Kontrollør", "Forbruksavgiften er ikke spesifisert"), (before.Status, before.CheckedBy, before.DiscrepancyNote));
        Assert.Equal(_clock.GetUtcNow().UtcDateTime, before.CheckedAt);
        Assert.Equal(checkedRevision, before.Revision);
    }

    [Fact]
    public async Task AChange_NeedsAReason()
    {
        var invoice = await RegisterAsync(SupplyInvoice());

        Assert.Equal("Reason", await ParameterOfAsync(() => _invoices.CorrectAsync(invoice.Id, invoice.Revision, SupplyInvoice(), "")));
        Assert.Empty((await ReviewAsync(invoice)).Revisions);
    }

    [Fact]
    public async Task AnOutOfDateScreen_IsRefused_AndNothingIsChanged()
    {
        var invoice = await RegisterAsync(SupplyInvoice());
        var seen = invoice.Revision;
        await _invoices.CorrectAsync(invoice.Id, seen, SupplyInvoice() with { Notes = "Fra den andre fanen" }, "Første endring");

        Assert.Equal(PowerInvoiceProblem.ChangedInTheMeantime, await ProblemOfAsync(() => _invoices.CorrectAsync(invoice.Id, seen, SupplyInvoice() with { Notes = "Utdatert" }, "Andre")));
        Assert.Equal(PowerInvoiceProblem.ChangedInTheMeantime, await ProblemOfAsync(() => _invoices.MarkCheckedAsync(invoice.Id, seen, null)));
        Assert.Equal(PowerInvoiceProblem.ChangedInTheMeantime, await ProblemOfAsync(() => _invoices.InvalidateAsync(invoice.Id, seen, "Utdatert")));

        var review = await ReviewAsync(invoice);
        Assert.Equal(("Fra den andre fanen", InvoiceStatus.Registered, 1), (review.Invoice.Notes, review.Invoice.Status, review.Revisions.Count));
    }

    [Fact]
    public async Task ARefusedChange_LeavesTheInvoiceAsItWas()
    {
        var invoice = await RegisterAsync(GridInvoice());

        await Assert.ThrowsAsync<ArgumentException>(() => _invoices.CorrectAsync(invoice.Id, invoice.Revision, GridInvoice() with { Supplier = " ", TotalInclVat = 1m }, "Feil"));

        var review = await ReviewAsync(invoice);
        Assert.Equal((GridSupplier, 1010.00m, 4, 1), (review.Invoice.Supplier, review.Invoice.TotalInclVat, review.Invoice.Lines.Count, review.Invoice.Revision));
    }

    [Fact]
    public async Task AnInvoiceThatDoesNotExist_GivesNotFound()
    {
        await RegisterAsync(SupplyInvoice());

        Assert.Null(await _invoices.GetInvoiceAsync(999));
        Assert.Equal(PowerInvoiceProblem.NotFound, await ProblemOfAsync(() => _invoices.MarkCheckedAsync(999, 1, null)));
        Assert.Equal(PowerInvoiceProblem.NotFound, await ProblemOfAsync(() => _invoices.CorrectAsync(999, 1, SupplyInvoice(), "x")));
    }

    [Fact]
    public async Task WithoutAFacility_NothingCanBeRegistered()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => _invoices.RegisterAsync(SupplyInvoice()));
    }

    // Discrepancies between the lines and the totals

    [Fact]
    public async Task LinesThatDoNotAddUpToTheTotal_ShowTheDifference_AndBlockTheCheck()
    {
        var input = GridInvoice() with { Lines = [.. GridInvoice().Lines.Take(3)] };

        var invoice = await RegisterAsync(input);

        var review = await ReviewAsync(invoice);
        var discrepancy = Assert.Single(review.Discrepancies);
        Assert.Equal((InvoiceDiscrepancyKind.LinesVersusTotal, 694.00m, 808.00m, 114.00m), (discrepancy.Kind, discrepancy.Expected, discrepancy.Stated, discrepancy.Difference));
        Assert.Equal([PowerInvoiceProblem.UnexplainedDiscrepancy], review.CheckBlockers);
        Assert.Equal(PowerInvoiceProblem.UnexplainedDiscrepancy, await ProblemOfAsync(() => _invoices.MarkCheckedAsync(invoice.Id, invoice.Revision, null)));
    }

    [Fact]
    public async Task AnExplainedDiscrepancy_StaysVisible_ButAllowsTheCheck()
    {
        var input = GridInvoice() with { Lines = [.. GridInvoice().Lines.Take(3)], DiscrepancyNote = "Forbruksavgiften er med på fakturaen men ikke spesifisert" };

        var invoice = await RegisterAsync(input);

        var review = await ReviewAsync(invoice);
        Assert.Single(review.Discrepancies);
        Assert.Empty(review.CheckBlockers);
        await _invoices.MarkCheckedAsync(invoice.Id, invoice.Revision, null);
    }

    [Fact]
    public async Task ARoundingLine_PartOfTheLines_RemovesTheDifference_WithoutHidingAnything()
    {
        var input = SupplyInvoice() with
        {
            TotalExVat = 913.05m,
            VatTotal = 228.26m,
            TotalInclVat = 1141.31m,
            Lines = [.. SupplyInvoice().Lines, new PowerInvoiceLineInput("Øresavrunding", 0.05m, InvoiceLineKind.Rounding)]
        };

        var invoice = await RegisterAsync(input);

        var review = await ReviewAsync(invoice);
        Assert.Empty(review.Discrepancies);
        Assert.Contains(review.Invoice.Lines, line => line.Kind == InvoiceLineKind.Rounding && line.Amount == 0.05m);
    }

    [Fact]
    public async Task LinesWithoutAKnownBasis_AreNotComparedWithAnyTotal()
    {
        var input = SupplyInvoice() with { LineAmountBasis = LineAmountBasis.NotStated, TotalExVat = null, VatTotal = null, VatRate = null };

        var invoice = await RegisterAsync(input);

        var review = await ReviewAsync(invoice);
        Assert.Empty(review.Discrepancies);
        Assert.Contains(InvoiceWarning.LinesCannotBeCompared, review.Warnings);
    }

    [Fact]
    public async Task LinesIncludingVat_AreComparedWithTheTotalIncludingVat()
    {
        var input = TotalOnly() with
        {
            LineAmountBasis = LineAmountBasis.InclVat,
            Lines = [new PowerInvoiceLineInput("Strøm", 300.00m), new PowerInvoiceLineInput("Nett", 150.00m)]
        };

        var invoice = await RegisterAsync(input);

        var discrepancy = Assert.Single((await ReviewAsync(invoice)).Discrepancies);
        Assert.Equal((InvoiceDiscrepancyKind.LinesVersusTotal, 450.00m, 500.00m, 50.00m), (discrepancy.Kind, discrepancy.Expected, discrepancy.Stated, discrepancy.Difference));
    }

    [Fact]
    public async Task ExVatPlusVat_ThatIsNotTheTotalInclVat_IsADiscrepancy()
    {
        var input = TotalOnly() with { TotalExVat = 400.00m, VatTotal = 99.00m };

        var invoice = await RegisterAsync(input);

        var discrepancy = Assert.Single((await ReviewAsync(invoice)).Discrepancies);
        Assert.Equal((InvoiceDiscrepancyKind.VatAddsUp, 499.00m, 500.00m), (discrepancy.Kind, discrepancy.Expected, discrepancy.Stated));
    }

    [Fact]
    public async Task AVatRate_ThatDoesNotGiveTheVat_IsADiscrepancy_ButOneCentOfRoundingIsNot()
    {
        var exact = await RegisterAsync(TotalOnly() with { TotalExVat = 400.00m, VatRate = 25m, VatTotal = 100.00m, TotalInclVat = 500.00m, DocumentReference = "TEST-A" });
        var rounded = await RegisterAsync(TotalOnly() with { TotalExVat = 400.02m, VatRate = 25m, VatTotal = 100.01m, TotalInclVat = 500.03m, DocumentReference = "TEST-B" });
        var off = await RegisterAsync(TotalOnly() with { TotalExVat = 400.00m, VatRate = 15m, VatTotal = 100.00m, TotalInclVat = 500.00m, DocumentReference = "TEST-C" });

        Assert.Empty((await ReviewAsync(exact)).Discrepancies);
        Assert.Empty((await ReviewAsync(rounded)).Discrepancies);
        var discrepancy = Assert.Single((await ReviewAsync(off)).Discrepancies);
        Assert.Equal((InvoiceDiscrepancyKind.VatRate, 60.00m, 100.00m), (discrepancy.Kind, discrepancy.Expected, discrepancy.Stated));
    }

    [Fact]
    public async Task AVatAmountOneCentBeyondTheRounding_IsADiscrepancy_AndBlocksTheCheck()
    {
        var invoice = await RegisterAsync(TotalOnly() with { TotalExVat = 400.02m, VatRate = 25m, VatTotal = 100.02m, TotalInclVat = 500.04m });

        var review = await ReviewAsync(invoice);

        var discrepancy = Assert.Single(review.Discrepancies);
        Assert.Equal((InvoiceDiscrepancyKind.VatRate, 100.01m, 100.02m), (discrepancy.Kind, discrepancy.Expected, discrepancy.Stated));
        Assert.Equal([PowerInvoiceProblem.UnexplainedDiscrepancy], review.CheckBlockers);
    }

    [Fact]
    public async Task ALineAmountOneCentOffQuantityTimesPrice_IsADiscrepancy_AndAHalfCentRoundedUpIsNot()
    {
        var rounded = new PowerInvoiceLineInput("Avrundet", 0.50m, InvoiceLineKind.Energy, InvoiceCostType.Variable, 1m, InvoiceLineUnit.Kwh, null, 0.495m);
        var oneCentOff = rounded with { Amount = 0.49m };

        var fine = await RegisterAsync(TotalOnly() with { DocumentReference = "TEST-A", Lines = [rounded], LineAmountBasis = LineAmountBasis.InclVat, TotalInclVat = 0.50m });
        var off = await RegisterAsync(TotalOnly() with { DocumentReference = "TEST-B", Lines = [oneCentOff], LineAmountBasis = LineAmountBasis.InclVat, TotalInclVat = 0.49m });

        Assert.Empty((await ReviewAsync(fine)).Discrepancies);
        var discrepancy = Assert.Single((await ReviewAsync(off)).Discrepancies);
        Assert.Equal((InvoiceDiscrepancyKind.LineQuantityTimesPrice, 0.50m, 0.49m, 1), (discrepancy.Kind, discrepancy.Expected, discrepancy.Stated, discrepancy.LineNumber));
    }

    [Fact]
    public async Task QuantityTimesPrice_ThatDoesNotGiveTheAmount_IsADiscrepancyOnThatLine()
    {
        var lines = GridInvoice().Lines.ToList();
        lines[0] = lines[0] with { Amount = 250.00m };
        lines[1] = lines[1] with { Quantity = 400.5m, UnitPrice = 0.22m, Amount = 88.11m };

        var invoice = await RegisterAsync(GridInvoice() with { Lines = lines, TotalExVat = 802.11m, VatTotal = 200.53m, TotalInclVat = 1002.64m });

        var discrepancy = Assert.Single((await ReviewAsync(invoice)).Discrepancies, found => found.Kind == InvoiceDiscrepancyKind.LineQuantityTimesPrice);
        Assert.Equal((1, 256.00m, 250.00m), (discrepancy.LineNumber, discrepancy.Expected, discrepancy.Stated));
    }

    // Validation

    [Theory]
    [InlineData("Supplier")]
    [InlineData("DocumentReference")]
    public async Task ASupplierAndAReference_AreRequired(string field)
    {
        var input = field == "Supplier" ? TotalOnly() with { Supplier = " " } : TotalOnly() with { DocumentReference = "" };

        Assert.Equal(field, await ParameterOfAsync(() => RegisterAsync(input)));
    }

    [Fact]
    public async Task InvalidDatesAndPeriods_AreRefused_WithTheNameOfTheField()
    {
        Assert.Equal("DueDate", await ParameterOfAsync(() => RegisterAsync(TotalOnly() with { DueDate = new DateOnly(2026, 12, 2) })));
        Assert.Equal("PeriodTo", await ParameterOfAsync(() => _invoices.RegisterAsync(TotalOnly() with { PeriodFrom = new DateOnly(2026, 11, 30), PeriodTo = new DateOnly(2026, 11, 1) })));
        Assert.Equal("InvoiceDate", await ParameterOfAsync(() => _invoices.RegisterAsync(TotalOnly() with { InvoiceDate = new DateOnly(1999, 12, 31) })));
        Assert.Equal("PeriodFrom", await ParameterOfAsync(() => _invoices.RegisterAsync(TotalOnly() with { PeriodFrom = new DateOnly(1999, 1, 1), PeriodTo = new DateOnly(2026, 1, 1) })));
    }

    [Fact]
    public async Task AFutureDate_OnlyGivesAWarning()
    {
        var invoice = await RegisterAsync(TotalOnly() with { InvoiceDate = new DateOnly(2026, 12, 20), PeriodFrom = new DateOnly(2026, 12, 1), PeriodTo = new DateOnly(2027, 1, 31) });

        var review = await ReviewAsync(invoice);

        Assert.Equal(InvoiceStatus.Registered, review.Invoice.Status);
        Assert.Equal([InvoiceWarning.FutureInvoiceDate, InvoiceWarning.FuturePeriod], review.Warnings);
    }

    [Fact]
    public async Task AmountsAndKwh_AreCheckedForPrecision_WithoutRounding()
    {
        Assert.Equal("TotalInclVat", await ParameterOfAsync(() => RegisterAsync(TotalOnly() with { TotalInclVat = 500.001m })));
        Assert.Equal("TotalExVat", await ParameterOfAsync(() => _invoices.RegisterAsync(TotalOnly() with { TotalExVat = 400.123m })));
        Assert.Equal("VatTotal", await ParameterOfAsync(() => _invoices.RegisterAsync(TotalOnly() with { VatTotal = 100.005m })));
        Assert.Equal("BilledKwh", await ParameterOfAsync(() => _invoices.RegisterAsync(TotalOnly() with { BilledKwh = 1.0000001m })));
        Assert.Equal("VatRate", await ParameterOfAsync(() => _invoices.RegisterAsync(TotalOnly() with { VatRate = 100.5m })));
        Assert.Equal("VatRate", await ParameterOfAsync(() => _invoices.RegisterAsync(TotalOnly() with { VatRate = -1m })));
        Assert.Equal("TotalInclVat", await ParameterOfAsync(() => _invoices.RegisterAsync(TotalOnly() with { TotalInclVat = 1_000_000_000m })));
    }

    [Fact]
    public async Task QuantityAndUnitPrice_KeepSixDecimals_AndAreRefusedBeyondThat()
    {
        var line = new PowerInvoiceLineInput("Strøm", 1.23m, InvoiceLineKind.Energy, InvoiceCostType.Variable, 1234.567891m, InvoiceLineUnit.Kwh, null, 0.000999m);

        var invoice = await RegisterAsync(TotalOnly() with { Lines = [line], LineAmountBasis = LineAmountBasis.InclVat, TotalInclVat = 1.23m });

        var stored = (await ReviewAsync(invoice)).Invoice.Lines[0];
        Assert.Equal((1234.567891m, 0.000999m), (stored.Quantity, stored.UnitPrice));
        Assert.Equal("Quantity", await ParameterOfAsync(() => _invoices.RegisterAsync(TotalOnly() with { Lines = [line with { Quantity = 1.0000001m }] })));
        Assert.Equal("UnitPrice", await ParameterOfAsync(() => _invoices.RegisterAsync(TotalOnly() with { Lines = [line with { UnitPrice = 0.0000001m }] })));
        Assert.Equal("Amount", await ParameterOfAsync(() => _invoices.RegisterAsync(TotalOnly() with { Lines = [line with { Amount = 1.234m }] })));
    }

    [Fact]
    public async Task ALine_NeedsADescription_AndOtherUnitNeedsAText()
    {
        Assert.Equal("Description", await ParameterOfAsync(() => RegisterAsync(TotalOnly() with { Lines = [new PowerInvoiceLineInput(" ", 1m)] })));
        Assert.Equal("UnitText", await ParameterOfAsync(() => _invoices.RegisterAsync(TotalOnly() with { Lines = [new PowerInvoiceLineInput("Leie", 1m, Unit: InvoiceLineUnit.Other)] })));
        Assert.Equal("UnitText", await ParameterOfAsync(() => _invoices.RegisterAsync(TotalOnly() with { Lines = [new PowerInvoiceLineInput("Strøm", 1m, Unit: InvoiceLineUnit.Kwh, UnitText: "stk")] })));

        var other = await _invoices.RegisterAsync(TotalOnly() with { Lines = [new PowerInvoiceLineInput("Leie", 1m, Quantity: 2m, Unit: InvoiceLineUnit.Other, UnitText: " stk ")] });

        Assert.Equal("stk", (await ReviewAsync(other)).Invoice.Lines[0].UnitText);
    }

    [Fact]
    public async Task TooManyLines_AreRefused()
    {
        var lines = Enumerable.Range(1, PowerInvoice.MaxLines + 1).Select(number => new PowerInvoiceLineInput($"Linje {number}", 1m)).ToList();

        Assert.Equal("Lines", await ParameterOfAsync(() => RegisterAsync(TotalOnly() with { Lines = lines })));
    }

    [Fact]
    public async Task TextThatIsTooLong_IsRefused()
    {
        Assert.Equal("Supplier", await ParameterOfAsync(() => RegisterAsync(TotalOnly() with { Supplier = new string('a', PowerInvoice.MaxSupplierLength + 1) })));
        Assert.Equal("Notes", await ParameterOfAsync(() => _invoices.RegisterAsync(TotalOnly() with { Notes = new string('a', PowerInvoice.MaxNotesLength + 1) })));
    }

    [Fact]
    public async Task ZeroAmounts_AreValid()
    {
        var invoice = await RegisterAsync(TotalOnly() with { TotalInclVat = 0m });

        Assert.Equal(0m, (await ReviewAsync(invoice)).Invoice.TotalInclVat);
    }

    // The list

    [Fact]
    public async Task TheList_HasTheNewestInvoiceDateFirst_AndTheLatestRegisteredFirstWithinADay()
    {
        await RegisterAsync(TotalOnly());
        await _invoices.RegisterAsync(GridInvoice());
        await _invoices.RegisterAsync(SupplyInvoice());

        var references = (await _invoices.GetInvoicesAsync()).Select(review => review.Invoice.DocumentReference);

        Assert.Equal([SupplyReference, "TEST-ENKEL-001", GridReference], references);
    }
}
