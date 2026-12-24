using ErbWeb.Data;
using ErbWeb.Services;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Tools;

/// <summary>
/// Demo data for the three donor projects of Database/ERB6_04_demo_donors_budget.sql (UNICEF, WFP, UNESCO):
/// a year of transactions, January to early December 2026, all in SDG, made with the same services as the screens, so the budget
/// (committed and spent), the sub-budgets, the approval routes and the journal entries move exactly as in real use.
///
///   dotnet run -- --sample-demo
///
///   - grant receipts from the donors and transfers to cash and mobile money (manual journal entries, posted)
///   - purchase requests: direct purchases (purchase -> receipt -> voucher -> approval -> payment -> journal -> posted)
///     and purchase orders (three quotations -> approval -> receipt -> voucher -> approval -> payment -> journal -> posted)
///   - direct payment vouchers: salaries, teacher incentives, cash assistance, rent, communications and per diem
///   - some documents are left part way, so the inbox and the commitments have something to show:
///     requests in approval or approved, orders issued but not delivered, vouchers approved but not paid,
///     and one paid voucher whose journal entry is still a draft
///
/// Runs only on a database that has the demo projects and no payment voucher or journal entry yet.
/// Do not run it on a live database.
/// </summary>
public static class SampleDemoRunner
{
    private static readonly string[] DemoProjects = ["UNICEF-WASH-2026", "WFP-FSL-2026", "UNESCO-EDU-2026"];
    private const string HeadOffice = "Khartoum - Head Office";

    private enum Outcome { Paid, PaidUnposted, Ordered, Approved, InApproval }

    private sealed record Item(string Code, string Description, string Unit, decimal Quantity, decimal Price);

    private sealed record Request(string Project, DateOnly Date, string Office, string Requester, string Justification,
                                  bool Direct, Outcome Outcome, string Supplier, Item[] Items, bool Urgent = false);

    private sealed record PayLine(string Code, string Description, decimal Amount, decimal? Quantity = null);

    /// <summary>A direct payment voucher. Payee: an e-mail for "Employee", a supplier name for "Supplier", else the payee's name.</summary>
    private sealed record Direct(string Project, DateOnly Date, string Office, string PayeeType, string Payee, string? PayeeReference,
                                 string Method, string Description, PayLine[] Lines, Outcome Outcome = Outcome.Paid);

    /// <summary>A journal line; WrittenIn is the currency its figures are written in (USD or EUR): it is saved in SDG.</summary>
    private sealed record JeLine(string Account, string? Project, string WrittenIn, decimal Debit, decimal Credit, string Description);

    /// <summary>A manual journal entry: a grant receipt or a transfer between bank, cash and mobile money.</summary>
    private sealed record Manual(DateOnly Date, string Description, JeLine[] Lines);

    private sealed record People(int Requester1, int Requester2, int Procurement, int Budget, int ProjectManager, int Payer, int Poster,
                                 Dictionary<string, int> ByEmail);

    private sealed record Ctx(IDbContextFactory<ErbDbContext> Factory, PurchasingService Purchasing, WorkflowService Workflow,
                              ReceiptService Receipts, PaymentVoucherService Vouchers, AccountingService Accounting,
                              AttachmentService Attachments, People People, Lookups Look, Random Rand, ILogger Log);

    private sealed record Lookups(Dictionary<(string Project, string Code, int Quarter), int> SubLines,
                                  Dictionary<string, int> Offices, Dictionary<string, int> Suppliers,
                                  Dictionary<string, int> Accounts, Dictionary<string, int> Projects,
                                  Dictionary<string, string> Currency, int ThreeQuotations, int Rfq);

    // Everything the demo saves is in SDG, the base currency (rate 1). The figures in the data below are written as in the
    // donors' budgets: USD for UNICEF and WFP, EUR for UNESCO. Each one is turned into whole SDG at these rates when it is
    // saved, the same rates that turned the budget lines of ERB6_04_demo_donors_budget.sql into SDG.
    private const string Sdg = "SDG";
    private const decimal SdgPerUsd = 2400m, SdgPerEur = 2592m;

    private static decimal ToSdg(string writtenIn, decimal amount) =>
        Math.Round(amount * (writtenIn == "EUR" ? SdgPerEur : SdgPerUsd), 0, MidpointRounding.AwayFromZero);

    /// <summary>A figure of a project's data in SDG: UNESCO's are written in EUR, the others in USD.</summary>
    private static decimal ToSdgFor(string project, decimal amount) => ToSdg(project.StartsWith("UNESCO") ? "EUR" : "USD", amount);

    private static DateOnly D(int month, int day) => new(2026, month, day);
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Today);

    // ================================================================== run

    public static async Task RunAsync(IServiceProvider services, ILogger log)
    {
        using var scope = services.CreateScope();
        var sp = scope.ServiceProvider;
        var factory = sp.GetRequiredService<IDbContextFactory<ErbDbContext>>();

        // the demo attaches generated PDFs to the direct vouchers: they must never go to a real file server
        if (sp.GetRequiredService<FileStore>().UsesFtp)
        {
            log.LogError("Storage:Mode is Ftp. Run the demo with Storage__Mode=Local so its files stay on this computer. Nothing was changed.");
            return;
        }

        await using (var db = await factory.CreateDbContextAsync())
        {
            var found = await db.Projects.CountAsync(p => DemoProjects.Contains(p.ProjectCode));
            if (found != DemoProjects.Length)
            {
                log.LogError("The demo projects were not found. Run Database/ERB6_04_demo_donors_budget.sql first. Nothing was changed.");
                return;
            }
            if (await db.PaymentVouchers.AnyAsync() || await db.JournalEntries.AnyAsync())
            {
                log.LogError("This database already has payment vouchers or journal entries, so the demo was not added. Nothing was changed.");
                return;
            }
        }

        var c = new Ctx(factory,
            sp.GetRequiredService<PurchasingService>(), sp.GetRequiredService<WorkflowService>(),
            sp.GetRequiredService<ReceiptService>(), sp.GetRequiredService<PaymentVoucherService>(),
            sp.GetRequiredService<AccountingService>(), sp.GetRequiredService<AttachmentService>(),
            await FindPeopleAsync(factory), await LoadLookupsAsync(factory), new Random(2026), log);

        // every event in date order, so document numbers follow the dates
        var events = new List<(DateOnly Date, int Order, string Label, Func<Task<string>> Run)>();
        foreach (var m in Manuals()) events.Add((m.Date, 0, m.Description, () => RunManualAsync(c, m)));
        foreach (var r in Requests()) events.Add((r.Date, 1, $"{r.Project}: {r.Justification}", () => RunRequestAsync(c, r)));
        foreach (var v in Directs()) events.Add((v.Date, 2, $"{v.Project}: {v.Description}", () => RunDirectAsync(c, v)));

        int ok = 0, failed = 0;
        foreach (var e in events.OrderBy(e => e.Date).ThenBy(e => e.Order))
        {
            try
            {
                var what = await e.Run();
                ok++;
                log.LogWarning("  {Date:yyyy-MM-dd} {Label}: {What}", e.Date, e.Label, what);
            }
            catch (Exception ex)
            {
                failed++;
                log.LogError("  {Date:yyyy-MM-dd} {Label}: FAILED - {Error}", e.Date, e.Label, ex.Message);
            }
        }
        log.LogWarning("Demo data finished: {Ok} done, {Failed} failed.", ok, failed);
    }

    // ================================================================== the data

    private static IEnumerable<Manual> Manuals()
    {
        // grant receipts: the bank is debited, restricted grant income credited, both on the project
        Manual Grant(DateOnly date, string project, string donor, int tranche, string currency, decimal amount, string bank) =>
            new(date, $"Grant receipt - {donor} tranche {tranche} ({project})",
            [
                new(bank, project, currency, amount, 0, $"{donor} transfer, tranche {tranche}"),
                new("4100", project, currency, 0, amount, $"{donor} grant income, tranche {tranche}")
            ]);
        yield return Grant(D(1, 12), "UNICEF-WASH-2026", "UNICEF", 1, "USD", 120000m, "1130");
        yield return Grant(D(1, 18), "WFP-FSL-2026", "WFP", 1, "USD", 150000m, "1130");
        yield return Grant(D(2, 10), "UNESCO-EDU-2026", "UNESCO", 1, "EUR", 70000m, "1130");
        yield return Grant(D(6, 8), "UNICEF-WASH-2026", "UNICEF", 2, "USD", 100000m, "1130");
        yield return Grant(D(7, 6), "WFP-FSL-2026", "WFP", 2, "USD", 120000m, "1130");
        yield return Grant(D(8, 12), "UNESCO-EDU-2026", "UNESCO", 2, "EUR", 55000m, "1130");

        // the mobile money wallet is topped up before each cash assistance round
        var round = 0;
        foreach (var date in new[] { D(2, 11), D(5, 13), D(8, 12), D(11, 11) })
        {
            round++;
            yield return new(date, $"Top-up of the mobile money wallet for cash round {round} (WFP-FSL-2026)",
            [
                new("1160", "WFP-FSL-2026", "USD", 22500m, 0, $"Mobile money top-up, cash round {round}"),
                new("1130", "WFP-FSL-2026", "USD", 0, 22500m, $"Bank transfer to the mobile money wallet, round {round}")
            ]);
        }

        // cash withdrawn for field payments (per diem, teacher incentives)
        foreach (var (date, q) in new[] { (D(1, 25), 1), (D(4, 2), 2), (D(7, 2), 3), (D(10, 1), 4) })
        {
            yield return new(date, $"Cash withdrawal for field payments, quarter {q}",
            [
                new("1120", null, "USD", 6000m, 0, $"Cash on hand for per diem and cash purchases, Q{q}"),
                new("1130", null, "USD", 0, 6000m, $"Cash withdrawn from the operating account, Q{q}"),
                new("1120", "UNESCO-EDU-2026", "EUR", q == 1 ? 6000m : 8500m, 0, $"Cash on hand for teacher incentives, Q{q}"),
                new("1130", "UNESCO-EDU-2026", "EUR", 0, q == 1 ? 6000m : 8500m, $"Cash withdrawn from the operating account, Q{q}")
            ]);
        }
    }

    private static IEnumerable<Request> Requests()
    {
        const string U = "UNICEF-WASH-2026", W = "WFP-FSL-2026", E = "UNESCO-EDU-2026";
        const string Mona = "mona.staff@demo.org", Ahmed = "ahmed.staff@demo.org";
        const string Kassala = "Kassala Field Office", PortSudan = "Port Sudan Office", Nyala = "Nyala Field Office", ElObeid = "El Obeid Field Office";
        var po = false; var direct = true;

        // UNICEF - Emergency WASH Response
        yield return new(U, D(1, 20), Kassala, Mona, "Rehabilitation of three hand pumps in Wad Sharifey camp", po, Outcome.Paid, "Kassala Water Works Supplies",
            [new("U2", "Hand pump spare parts kit (India Mark II)", "Set", 12, 310m), new("U2", "HDPE pipe 63 mm, 100 m roll", "Roll", 20, 185m)]);
        yield return new(U, D(2, 8), PortSudan, Ahmed, "Hygiene kits for 500 displaced households in Port Sudan gathering sites", po, Outcome.Paid, "Clean Water Hygiene Products",
            [new("U3", "Family hygiene kit (soap, jerrycan, bucket, sanitary items)", "Set", 500, 14.50m)]);
        yield return new(U, D(2, 22), Kassala, Mona, "Hygiene promotion sessions - refreshments and printed materials", direct, Outcome.Paid, "Al-Amal Trading Co.",
            [new("U4", "Refreshments for community hygiene sessions", "Day", 10, 85m), new("U4", "Printed hygiene posters (IEC materials)", "Piece", 200, 1.75m)]);
        yield return new(U, D(3, 15), Kassala, Ahmed, "Portable water quality testing kits", direct, Outcome.Paid, "Kassala Water Works Supplies",
            [new("U6", "Portable water quality testing kit (chlorine, pH, turbidity)", "Set", 2, 1450m)]);
        yield return new(U, D(4, 12), PortSudan, Mona, "Water trucking to Sinkat during the dry season", po, Outcome.Paid, "Sahel Logistics and Transport",
            [new("U5", "Water trucking, 10 m3 per trip", "Trip", 120, 38m)]);
        yield return new(U, D(5, 6), Kassala, Ahmed, "Elevated water tanks for three health centres", po, Outcome.Paid, "Kassala Water Works Supplies",
            [new("U2", "Plastic water tank, 10,000 litres", "Piece", 6, 1150m), new("U2", "Steel tank stand, fabricated and installed", "Piece", 6, 650m)]);
        yield return new(U, D(6, 3), Kassala, Mona, "Chlorine and water purification tablets for the cholera response", direct, Outcome.Paid, "Clean Water Hygiene Products",
            [new("U3", "Water purification tablets (box of 100 strips)", "Box", 300, 9.20m), new("U3", "HTH chlorine 70%, 45 kg drum", "Piece", 10, 165m)], Urgent: true);
        yield return new(U, D(8, 11), PortSudan, Ahmed, "Hygiene kits - second distribution", po, Outcome.Paid, "Clean Water Hygiene Products",
            [new("U3", "Family hygiene kit (soap, jerrycan, bucket, sanitary items)", "Set", 450, 14.80m)]);
        yield return new(U, D(9, 7), Kassala, Mona, "Post-distribution monitoring survey of the hygiene kits", direct, Outcome.Paid, "Al-Amal Trading Co.",
            [new("U7", "Enumerators, daily rate", "Day", 40, 25m), new("U7", "Mobile data bundles for survey tablets", "Pack", 10, 15m)]);
        yield return new(U, D(10, 14), Kassala, Ahmed, "Solar pumping system for the Girba borehole", po, Outcome.Ordered, "Kassala Water Works Supplies",
            [new("U2", "Solar submersible pump set with panels and controller", "Set", 1, 9800m)]);
        yield return new(U, D(11, 18), PortSudan, Mona, "Kits for 40 hygiene promotion volunteers", direct, Outcome.Approved, "Al-Amal Trading Co.",
            [new("U4", "Volunteer kit (bag, T-shirt, cap, flip chart)", "Set", 40, 45m)]);
        yield return new(U, D(12, 6), Kassala, Ahmed, "Latrine cleaning tools for the camp blocks", direct, Outcome.InApproval, "Clean Water Hygiene Products",
            [new("U3", "Latrine cleaning tools set", "Set", 100, 22m)]);

        // WFP - Food Security and Livelihoods
        yield return new(W, D(1, 25), Nyala, Ahmed, "Sorghum seed for 600 farming households", po, Outcome.Paid, "Kordofan Agro Supplies",
            [new("F3", "Certified sorghum seed, 50 kg bag", "Bag", 180, 42m)]);
        yield return new(W, D(2, 16), ElObeid, Mona, "Hand tools for the farmer groups", po, Outcome.Paid, "Kordofan Agro Supplies",
            [new("F3", "Hoe with handle", "Piece", 500, 4.80m), new("F3", "Sickle", "Piece", 400, 3.20m)]);
        yield return new(W, D(3, 9), Nyala, Ahmed, "Truck hire for the seed distribution", direct, Outcome.Paid, "Sahel Logistics and Transport",
            [new("F4", "Truck hire, Nyala to the distribution points", "Trip", 14, 240m)]);
        yield return new(W, D(4, 20), ElObeid, Mona, "Farmer field school training - season 1", direct, Outcome.Paid, "Blue Nile Fuel Station",
            [new("F5", "Training venue and refreshments", "Day", 6, 210m), new("F5", "Demonstration plot inputs", "Lot", 1, 950m)]);
        yield return new(W, D(5, 25), Nyala, Ahmed, "Warehouse rental and fumigation for food stocks", po, Outcome.Paid, "Sahel Logistics and Transport",
            [new("F4", "Warehouse rental, Nyala", "Month", 3, 900m), new("F4", "Fumigation of the warehouse", "Service", 1, 650m)]);
        yield return new(W, D(7, 8), ElObeid, Mona, "Vegetable seeds and treadle pumps for home gardens", po, Outcome.Paid, "Kordofan Agro Supplies",
            [new("F3", "Vegetable seed kit (okra, tomato, onion, jirjir)", "Set", 400, 9.50m), new("F3", "Treadle irrigation pump", "Piece", 20, 185m)]);
        yield return new(W, D(8, 19), Nyala, Ahmed, "Post-distribution monitoring after cash round 3", direct, Outcome.Paid, "Al-Amal Trading Co.",
            [new("F6", "Enumerators, daily rate", "Day", 36, 22m), new("F6", "Transport for the enumerators", "Trip", 8, 60m)]);
        yield return new(W, D(9, 22), ElObeid, Mona, "Truck hire for the food distribution", direct, Outcome.Paid, "Sahel Logistics and Transport",
            [new("F4", "Truck hire, El Obeid to the villages", "Trip", 16, 230m)]);
        yield return new(W, D(10, 20), Nyala, Ahmed, "Wheat seed for the winter season", po, Outcome.Ordered, "Kordofan Agro Supplies",
            [new("F3", "Certified wheat seed, 50 kg bag", "Bag", 150, 48m)]);
        yield return new(W, D(11, 25), ElObeid, Mona, "Farmer field school training - season 2", direct, Outcome.Approved, "Blue Nile Fuel Station",
            [new("F5", "Training venue and refreshments", "Day", 6, 215m)]);
        yield return new(W, D(12, 3), Nyala, Ahmed, "Hermetic storage bags for the harvest", direct, Outcome.PaidUnposted, "Kordofan Agro Supplies",
            [new("F3", "Hermetic grain storage bag, 100 kg", "Piece", 500, 2.60m)]);

        // UNESCO - Education in Emergencies (prices written in EUR, saved in SDG)
        yield return new(E, D(2, 18), ElObeid, Mona, "Learning kits for 1,200 pupils in the learning spaces", po, Outcome.Paid, "Bright Future Educational Supplies",
            [new("E2", "Student learning kit (exercise books, pencils, ruler, bag)", "Set", 1200, 4.90m)]);
        yield return new(E, D(3, 10), ElObeid, Ahmed, "Construction of two temporary learning spaces", po, Outcome.Paid, "Darfur Building Contractors",
            [new("E4", "Temporary learning space (tent classroom with concrete floor)", "Piece", 2, 4200m)]);
        yield return new(E, D(4, 14), HeadOffice, Mona, "Teacher training workshop - psychosocial support", direct, Outcome.Paid, "Al-Amal Trading Co.",
            [new("E3", "Workshop venue and meals", "Day", 5, 380m), new("E3", "Training materials", "Set", 40, 12m)]);
        yield return new(E, D(5, 12), ElObeid, Ahmed, "Teacher kits and blackboards", po, Outcome.Paid, "Bright Future Educational Supplies",
            [new("E2", "Teacher kit", "Set", 60, 38m), new("E2", "Blackboard with stand", "Piece", 30, 65m)]);
        yield return new(E, D(6, 16), PortSudan, Mona, "Two more learning spaces at the Port Sudan gathering sites", po, Outcome.Paid, "Darfur Building Contractors",
            [new("E4", "Temporary learning space (tent classroom with concrete floor)", "Piece", 2, 4300m)]);
        yield return new(E, D(8, 4), ElObeid, Ahmed, "Back-to-school learning kits", po, Outcome.Paid, "Bright Future Educational Supplies",
            [new("E2", "Student learning kit (exercise books, pencils, ruler, bag)", "Set", 1000, 5.10m)]);
        yield return new(E, D(9, 15), HeadOffice, Mona, "Early grade reading assessment - data collection", direct, Outcome.Paid, "Al-Amal Trading Co.",
            [new("E5", "Assessors, daily rate", "Day", 30, 28m)]);
        yield return new(E, D(10, 6), ElObeid, Ahmed, "Teacher training - literacy methods", direct, Outcome.Paid, "Al-Amal Trading Co.",
            [new("E3", "Workshop venue and meals", "Day", 4, 390m)]);
        yield return new(E, D(11, 10), PortSudan, Mona, "Latrine blocks for the learning spaces", po, Outcome.Ordered, "Darfur Building Contractors",
            [new("E4", "Latrine block (two stances, hand-washing station)", "Piece", 2, 3600m)]);
        yield return new(E, D(12, 2), ElObeid, Ahmed, "Recreational kits for the learning spaces", direct, Outcome.InApproval, "Bright Future Educational Supplies",
            [new("E2", "Recreation kit (balls, ropes, games)", "Set", 25, 120m)]);
    }

    private static IEnumerable<Direct> Directs()
    {
        const string U = "UNICEF-WASH-2026", W = "WFP-FSL-2026", E = "UNESCO-EDU-2026";
        string Month(int m) => new DateTime(2026, m, 1).ToString("MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture);

        // monthly salaries and teacher incentives
        for (var m = 1; m <= 11; m++)
        {
            var payday = D(m, 25);
            yield return new(U, payday, "Kassala Field Office", "Other", "UNICEF WASH project staff (payroll)", $"PAYROLL-U-{m:00}", "BankTransfer",
                $"WASH project salaries, {Month(m)}", [new("U1", $"Salaries of 4 WASH officers and hygiene promoters, {Month(m)}", 3800m, 4)]);
            yield return new(W, payday, "Nyala Field Office", "Other", "WFP FSL field staff (payroll)", $"PAYROLL-W-{m:00}", "BankTransfer",
                $"FSL field staff salaries, {Month(m)}", [new("F1", $"Salaries of 4 field staff and extension workers, {Month(m)}", 3300m, 4)]);
            if (m >= 2)
                yield return new(E, payday, "El Obeid Field Office", "Other", "Volunteer teachers, El Obeid learning spaces", $"INCENTIVE-{m:00}", "Cash",
                    $"Teacher incentives, {Month(m)}", [new("E1", $"Incentives of 30 volunteer teachers, {Month(m)}", 2700m, 30)]);
        }
        // December payroll: approved and waiting for payment (UNICEF), still in approval (WFP)
        yield return new(U, D(12, 8), "Kassala Field Office", "Other", "UNICEF WASH project staff (payroll)", "PAYROLL-U-12", "BankTransfer",
            "WASH project salaries, December 2026", [new("U1", "Salaries of 4 WASH officers and hygiene promoters, December 2026", 3800m, 4)], Outcome.Approved);
        yield return new(W, D(12, 8), "Nyala Field Office", "Other", "WFP FSL field staff (payroll)", "PAYROLL-W-12", "BankTransfer",
            "FSL field staff salaries, December 2026", [new("F1", "Salaries of 4 field staff and extension workers, December 2026", 3300m, 4)], Outcome.InApproval);

        // cash assistance rounds, paid through mobile money
        var round = 0;
        foreach (var date in new[] { D(2, 12), D(5, 14), D(8, 13), D(11, 12) })
        {
            round++;
            yield return new(W, date, "Nyala Field Office", "Other", $"Cash assistance round {round} - 440 households, Nyala", $"Distribution list CR-{round:00}", "MobileMoney",
                $"Unconditional cash assistance, round {round}", [new("F2", $"Cash transfer of 120,000 SDG to each of 440 households, round {round}", 22000m, 440)]);
        }

        // office rent (quarterly, in advance) and communications
        foreach (var (date, q) in new[] { (D(1, 5), 1), (D(4, 5), 2), (D(7, 5), 3), (D(10, 5), 4) })
        {
            var method = q % 2 == 0 ? "Cheque" : "BankTransfer";
            yield return new(U, date, HeadOffice, "Supplier", "Nile Properties Ltd.", null, method, $"Office rent, quarter {q} 2026 - UNICEF share",
                [new("U9", $"Head office rent, Q{q} 2026 (project share)", 3000m)]);
            yield return new(W, date, HeadOffice, "Supplier", "Nile Properties Ltd.", null, method, $"Office rent, quarter {q} 2026 - WFP share",
                [new("F8", $"Head office rent, Q{q} 2026 (project share)", 3000m)]);
            if (q >= 2)
                yield return new(E, date, HeadOffice, "Supplier", "Nile Properties Ltd.", null, "BankTransfer", $"Office rent, quarter {q} 2026 - UNESCO share",
                    [new("E8", $"Head office rent, Q{q} 2026 (project share)", 2000m)]);
        }
        foreach (var (date, q) in new[] { (D(3, 29), 1), (D(6, 28), 2), (D(9, 28), 3), (D(12, 1), 4) })
        {
            yield return new(U, date, HeadOffice, "Supplier", "Sudanet Communications", null, "BankTransfer", $"Internet and phones, quarter {q} - UNICEF share",
                [new("U10", $"Internet and phone airtime, Q{q} 2026", 900m)]);
            yield return new(W, date, HeadOffice, "Supplier", "Sudanet Communications", null, "BankTransfer", $"Internet and phones, quarter {q} - WFP share",
                [new("F9", $"Internet and phone airtime, Q{q} 2026", 900m)]);
            yield return new(E, date, HeadOffice, "Supplier", "Sudanet Communications", null, "BankTransfer", $"Internet and phones, quarter {q} - UNESCO share",
                [new("E7", $"Internet and phone airtime, Q{q} 2026", 650m)]);
        }

        // per diem for field missions, paid in cash to the employee
        yield return new(U, D(3, 3), "Kassala Field Office", "Employee", "mona.staff@demo.org", null, "Cash", "Per diem - hygiene promotion field mission, Kassala",
            [new("U8", "Per diem, 6 days", 420m, 6)]);
        yield return new(W, D(4, 7), "Nyala Field Office", "Employee", "ahmed.staff@demo.org", null, "Cash", "Per diem - seed distribution monitoring, Nyala",
            [new("F7", "Per diem, 6 days", 360m, 6)]);
        yield return new(E, D(5, 18), "El Obeid Field Office", "Employee", "ahmed.staff@demo.org", null, "Cash", "Per diem - learning spaces supervision, El Obeid",
            [new("E6", "Per diem, 5 days", 320m, 5)]);
        yield return new(U, D(7, 14), "Port Sudan Office", "Employee", "ahmed.staff@demo.org", null, "Cash", "Per diem - hygiene kit distribution, Port Sudan",
            [new("U8", "Per diem, 5 days", 380m, 5)]);
        yield return new(W, D(9, 9), "El Obeid Field Office", "Employee", "mona.staff@demo.org", null, "Cash", "Per diem - farmer field school follow-up, El Obeid",
            [new("F7", "Per diem, 5 days", 300m, 5)]);
        yield return new(U, D(10, 19), "Kassala Field Office", "Employee", "mona.staff@demo.org", null, "Cash", "Per diem - solar pump site survey, Kassala",
            [new("U8", "Per diem, 6 days", 450m, 6)]);
        yield return new(E, D(10, 26), "Port Sudan Office", "Employee", "mona.staff@demo.org", null, "Cash", "Per diem - learning spaces monitoring, Port Sudan",
            [new("E6", "Per diem, 5 days", 350m, 5)]);
    }

    // ================================================================== setup

    private static async Task<People> FindPeopleAsync(IDbContextFactory<ErbDbContext> factory)
    {
        await using var db = await factory.CreateDbContextAsync();
        var users = await db.Users.AsNoTracking().Where(u => u.IsActive && u.SignatureImage != null)
            .ToDictionaryAsync(u => u.Email.ToLower(), u => u.UserId);
        int Get(string email) => users.TryGetValue(email, out var id) ? id
            : throw new InvalidOperationException($"Demo user {email} (active, with a signature) was not found. Run ERB6_04_demo_donors_budget.sql first.");
        return new People(Get("mona.staff@demo.org"), Get("ahmed.staff@demo.org"), Get("huda.procurement@demo.org"), Get("khalid.budget@demo.org"),
                          Get("layla.pm@demo.org"), Get("sara.finance@demo.org"), Get("omar.finance@demo.org"), users);
    }

    private static async Task<Lookups> LoadLookupsAsync(IDbContextFactory<ErbDbContext> factory)
    {
        await using var db = await factory.CreateDbContextAsync();
        var subLines = await (from s in db.SubBudgetLines.AsNoTracking()
                              join h in db.SubBudgets.AsNoTracking() on s.SubBudgetId equals h.SubBudgetId
                              join b in db.BudgetLines.AsNoTracking() on s.BudgetLineId equals b.BudgetLineId
                              join p in db.Projects.AsNoTracking() on b.ProjectId equals p.ProjectId
                              where DemoProjects.Contains(p.ProjectCode) && h.BudgetYear == 2026
                              select new { p.ProjectCode, b.BudgetCode, h.BudgetQuarter, s.SubBudgetLineId }).ToListAsync();
        var methods = await db.ProcurementMethods.AsNoTracking().Where(m => m.IsActive).ToDictionaryAsync(m => m.MethodName, m => m.MethodId);
        var projects = await db.Projects.AsNoTracking().Where(p => DemoProjects.Contains(p.ProjectCode)).ToListAsync();
        return new Lookups(
            subLines.ToDictionary(x => (x.ProjectCode, x.BudgetCode, x.BudgetQuarter), x => x.SubBudgetLineId),
            await db.Locations.AsNoTracking().ToDictionaryAsync(l => l.LocationName, l => l.LocationId),
            await db.Suppliers.AsNoTracking().Where(s => s.IsApproved).ToDictionaryAsync(s => s.SupplierName, s => s.SupplierId),
            await db.ChartOfAccounts.AsNoTracking().ToDictionaryAsync(a => a.AccountCode, a => a.AccountId),
            projects.ToDictionary(p => p.ProjectCode, p => p.ProjectId),
            projects.ToDictionary(p => p.ProjectCode, p => p.Currency.Trim()),
            methods.TryGetValue("Three Quotations", out var three) ? three : throw new InvalidOperationException("The procurement method \"Three Quotations\" was not found."),
            methods.TryGetValue("RFQ", out var rfq) ? rfq : three);
    }

    private static int SubLine(Ctx c, string project, string code, DateOnly date)
    {
        var quarter = (date.Month - 1) / 3 + 1;
        return c.Look.SubLines.TryGetValue((project, code, quarter), out var id) ? id
            : throw new InvalidOperationException($"No sub-budget line for {project} {code} in quarter {quarter}.");
    }

    private static int Office(Ctx c, string name) =>
        c.Look.Offices.TryGetValue(name, out var id) ? id : throw new InvalidOperationException($"Office \"{name}\" was not found.");

    private static int SupplierId(Ctx c, string name) =>
        c.Look.Suppliers.TryGetValue(name, out var id) ? id : throw new InvalidOperationException($"Approved supplier \"{name}\" was not found.");

    /// <summary>A working day (Sunday to Thursday) some days after a date, never after today.</summary>
    private static DateOnly After(Ctx c, DateOnly from, int minDays, int maxDays)
    {
        var date = from.AddDays(c.Rand.Next(minDays, maxDays + 1));
        while (date.DayOfWeek is DayOfWeek.Friday or DayOfWeek.Saturday) date = date.AddDays(1);
        return date > Today ? Today : date;
    }

    private static void Check(Result r, string what)
    {
        if (!r.Ok) throw new InvalidOperationException($"{what}: {r.Error}");
    }

    private static Actor Staff(int userId) => new(userId, false, false, false);
    private static Actor Buyer(Ctx c) => new(c.People.Procurement, false, true, false);
    private static Actor Payer(Ctx c) => new(c.People.Payer, false, false, true);

    private static async Task<string> NumberOfDocAsync(Ctx c, int id)
    {
        await using var db = await c.Factory.CreateDbContextAsync();
        return await db.PurchaseDocuments.AsNoTracking().Where(d => d.DocumentId == id).Select(d => d.DocNumber).FirstAsync();
    }

    private static async Task<string> NumberOfPvAsync(Ctx c, int id)
    {
        await using var db = await c.Factory.CreateDbContextAsync();
        return await db.PaymentVouchers.AsNoTracking().Where(v => v.PVId == id).Select(v => v.PVNumber).FirstAsync();
    }

    // ================================================================== approval route

    /// <summary>Approves every pending step of a running route, each by the person it is assigned to; the last step goes to the project manager.</summary>
    private static async Task ApproveRouteAsync(Ctx c, string kind, int id)
    {
        for (var guard = 0; guard < 10; guard++)
        {
            int taskId, assignee;
            await using (var db = await c.Factory.CreateDbContextAsync())
            {
                var pending = await (from t in db.WorkflowTasks.AsNoTracking()
                                     join i in db.WorkflowInstances.AsNoTracking() on t.InstanceId equals i.InstanceId
                                     where i.DocType == kind && i.DocumentId == id && i.Status == "InProgress" && t.Status == "Pending"
                                     select new { t.TaskId, t.AssignedToId }).FirstOrDefaultAsync();
                if (pending is null) return;   // route complete
                (taskId, assignee) = (pending.TaskId, pending.AssignedToId);
            }

            await c.Workflow.OpenTaskAsync(taskId, assignee);
            var context = await c.Workflow.GetTaskContextAsync(taskId, assignee) ?? throw new InvalidOperationException($"Task {taskId} not found.");
            int? next = null;
            if (!context.IsFinal)
            {
                var candidates = context.NextCandidates.Select(x => x.UserId).ToList();
                next = candidates.Contains(c.People.ProjectManager) ? c.People.ProjectManager
                     : candidates.Contains(c.People.Budget) ? c.People.Budget
                     : candidates.FirstOrDefault() is var first and > 0 ? first
                     : throw new InvalidOperationException($"Nobody can receive the step after \"{context.StepName}\".");
            }
            var acted = await c.Workflow.ActAsync(taskId, "approve", "Approved.", next, assignee);
            if (!acted.Ok) throw new InvalidOperationException($"Approval of {kind} {id} failed: {acted.Message}");
        }
        throw new InvalidOperationException($"The route of {kind} {id} did not finish.");
    }

    // ================================================================== manual journal entries

    private static async Task<string> RunManualAsync(Ctx c, Manual m)
    {
        var edit = new JeEdit
        {
            EntryDate = m.Date, JEType = "Manual", Description = m.Description,
            Lines = m.Lines.Select(l => new JeLineEdit
            {
                AccountId = c.Look.Accounts[l.Account],
                ProjectId = l.Project is null ? null : c.Look.Projects[l.Project],
                Description = l.Description, Currency = Sdg, ExchangeRate = 1m,
                Debit = ToSdg(l.WrittenIn, l.Debit), Credit = ToSdg(l.WrittenIn, l.Credit)
            }).ToList()
        };
        var (saved, jeId) = await c.Accounting.SaveDraftAsync(edit, c.People.Payer);
        Check(saved, "Saving the journal entry");
        Check(await c.Accounting.PostAsync(jeId, c.People.Poster), "Posting the journal entry");
        await using var db = await c.Factory.CreateDbContextAsync();
        return "posted " + await db.JournalEntries.AsNoTracking().Where(j => j.JEId == jeId).Select(j => j.JENumber).FirstAsync();
    }

    // ================================================================== purchase requests

    private static async Task<string> RunRequestAsync(Ctx c, Request r)
    {
        var requester = c.People.ByEmail[r.Requester];
        var edit = new DocEdit
        {
            DocType = "PR", DocDate = r.Date, RequiredByDate = r.Date.AddDays(r.Urgent ? 5 : 21),
            Justification = r.Justification, Priority = r.Urgent ? "Urgent" : "Normal",
            LocationId = Office(c, r.Office), FulfilmentType = r.Direct ? "DirectPurchase" : "PO",
            Items = r.Items.Select(i => new DocItemEdit
            {
                SubBudgetLineId = SubLine(c, r.Project, i.Code, r.Date), Description = i.Description, Unit = i.Unit,
                Quantity = i.Quantity, Frequency = 1, EstimatedUnitPrice = ToSdgFor(r.Project, i.Price)
            }).ToList()
        };
        var (saved, prId) = await c.Purchasing.SaveAsync(edit, Staff(requester));
        Check(saved, "Saving the request");
        Check(await c.Purchasing.SubmitAsync("PR", prId, Staff(requester), c.People.Budget), "Submitting the request");
        var number = await NumberOfDocAsync(c, prId);
        if (r.Outcome == Outcome.InApproval) return $"{number} waiting for the budget approver";

        await ApproveRouteAsync(c, "PR", prId);
        if (r.Outcome == Outcome.Approved) return $"{number} approved (committed, not yet bought)";

        return r.Direct ? await BuyDirectAsync(c, r, prId, number) : await OrderAsync(c, r, prId, number);
    }

    private static async Task<string> BuyDirectAsync(Ctx c, Request r, int prId, string number)
    {
        var detail = await c.Purchasing.GetDetailAsync(prId, "PR", Buyer(c)) ?? throw new InvalidOperationException("Request not found.");
        var bought = After(c, r.Date, 2, 5);
        // the real price is usually a little under the estimate
        var lines = detail.Items.Select(i => new DirectPurchaseLine
        {
            ItemId = i.ItemId, Quantity = i.Quantity, Frequency = i.Frequency,
            UnitPrice = Math.Max(1m, Math.Round(i.EstimatedUnitPrice * (decimal)(0.93 + c.Rand.NextDouble() * 0.07), 0))
        }).ToList();
        Check(await c.Purchasing.RecordDirectPurchaseAsync(prId, SupplierId(c, r.Supplier), bought, $"RCPT-{c.Rand.Next(10000, 99999)}", lines, Buyer(c)),
              "Recording the purchase");
        await ReceiveAllAsync(c, prId, bought, detail.Doc.LocationId);
        var pv = await PayAsync(c, prId, c.Look.Currency[r.Project], bought, post: r.Outcome != Outcome.PaidUnposted);
        return $"{number} bought directly, received, paid with {pv}";
    }

    private static async Task<string> OrderAsync(Ctx c, Request r, int prId, string number)
    {
        var edit = await c.Purchasing.NewPoFromPrAsync(prId, c.People.Procurement) ?? throw new InvalidOperationException("Nothing left to order on the request.");
        var poDate = After(c, r.Date, 4, 9);
        var winner = SupplierId(c, r.Supplier);
        var others = c.Look.Suppliers.Values.Where(s => s != winner).OrderBy(_ => c.Rand.Next()).Take(2).ToList();
        var method = r.Items.Sum(i => i.Quantity * ToSdgFor(r.Project, i.Price)) >= 19_200_000m ? c.Look.Rfq : c.Look.ThreeQuotations;

        // the agreed price is the winning quotation, a little under the estimate
        foreach (var it in edit.Items)
            it.AgreedUnitPrice = Math.Max(1m, Math.Round(it.EstimatedUnitPrice * (decimal)(0.95 + c.Rand.NextDouble() * 0.05), 0));
        var total = edit.Items.Sum(i => Money.Line(ItemUnits.Total(i.Quantity, i.Frequency), i.AgreedUnitPrice ?? i.EstimatedUnitPrice));

        edit.DocDate = poDate;
        if (edit.RequiredByDate is DateOnly req && req < poDate) edit.RequiredByDate = poDate.AddDays(14);
        edit.SupplierId = winner;
        edit.DeliveryDate = poDate.AddDays(10);
        edit.PaymentTerms = "Payment within 30 days of delivery and invoice";
        edit.DeliveryTerms = $"Delivered to the {r.Office}";
        edit.Proc = new ProcEdit
        {
            MethodId = method,
            MethodJustification = method == c.Look.Rfq
                ? "Value above 19,200,000 SDG: request for quotations sent to registered suppliers, as the donor agreement requires."
                : "Value under 19,200,000 SDG: three written quotations, as the procurement policy requires.",
            TenderReference = $"RFQ-2026-{c.Rand.Next(1000, 9999)}",
            IssueDate = poDate.AddDays(-6), ClosingDate = poDate.AddDays(-3), EvaluationDate = poDate.AddDays(-2),
            EvaluationSummary = "Three quotations compared on price, specifications and delivery time.",
            AwardDate = poDate, AwardJustification = "Lowest compliant quotation, meets the specifications and the delivery time.",
            DonorRulesApplied = c.Look.Projects.ContainsKey(r.Project) ? r.Project.Split('-')[0] + " procurement rules" : null,
            ConflictOfInterestDeclared = true
        };
        edit.Bids = new[] { winner }.Concat(others).Select((s, n) => new BidEdit
        {
            SupplierId = s, IsSelected = n == 0,
            BidAmount = n == 0 ? total : Math.Round(total * (decimal)(1.04 + c.Rand.NextDouble() * 0.15), 0),
            Remarks = n == 0 ? "Lowest compliant quotation" : null
        }).ToList();

        var (saved, poId) = await c.Purchasing.SaveAsync(edit, Buyer(c));
        Check(saved, "Saving the purchase order");
        Check(await c.Purchasing.SubmitAsync("PO", poId, Buyer(c), c.People.Budget), "Submitting the purchase order");
        await ApproveRouteAsync(c, "PO", poId);
        var poNumber = await NumberOfDocAsync(c, poId);
        if (r.Outcome == Outcome.Ordered) return $"{number} -> {poNumber} issued (committed, not yet delivered)";

        var delivered = After(c, poDate, 5, 12);
        await ReceiveAllAsync(c, poId, delivered, edit.LocationId);
        var pv = await PayAsync(c, poId, edit.Currency, delivered, post: r.Outcome != Outcome.PaidUnposted);
        return $"{number} -> {poNumber} delivered, paid with {pv}";
    }

    private static async Task ReceiveAllAsync(Ctx c, int documentId, DateOnly date, int? locationId)
    {
        var rows = await c.Receipts.GetItemRowsAsync(documentId, c.People.Procurement);
        var lines = rows.Where(r => r.Outstanding > 0).Select(r => new GrLineEdit { ItemId = r.ItemId, Accepted = r.Outstanding }).ToList();
        if (lines.Count == 0) return;
        var (saved, grId) = await c.Receipts.SaveDraftAsync(new GrEdit
        {
            DocumentId = documentId, ReceiptDate = date, LocationId = locationId,
            DeliveryNoteNumber = $"DN-{c.Rand.Next(10000, 99999)}", Lines = lines
        }, c.People.Procurement, isManager: false);
        Check(saved, "Goods receipt");
        Check(await c.Receipts.ConfirmAsync(grId, c.People.Procurement), "Confirming the goods receipt");
    }

    /// <summary>Voucher for everything left on the order -> approval -> payment -> journal entry (posted unless asked not to).</summary>
    private static async Task<string> PayAsync(Ctx c, int documentId, string currency, DateOnly invoiceDate, bool post)
    {
        var edit = await c.Vouchers.NewEditAsync(documentId, c.People.Payer) ?? throw new InvalidOperationException("Nothing left to pay on the order.");
        var methods = currency == Sdg ? new[] { "BankTransfer", "BankTransfer", "Cheque", "Cash" } : new[] { "BankTransfer", "BankTransfer", "Cheque" };
        var method = methods[c.Rand.Next(methods.Length)];
        var pvDate = After(c, invoiceDate, 0, 3);
        var payDate = After(c, pvDate, 1, 5);

        edit.InvoiceNumber = $"INV-{c.Rand.Next(100000, 999999)}";
        edit.InvoiceDate = invoiceDate;
        edit.PVDate = pvDate;
        edit.PaymentMethod = method;
        edit.Description = $"Payment for {edit.DocNumber}";
        var (saved, pvId) = await c.Vouchers.SaveAsync(edit, Buyer(c));
        Check(saved, "Saving the payment voucher");
        Check(await c.Vouchers.SubmitAsync(pvId, Buyer(c), c.People.Budget), "Submitting the payment voucher");
        await ApproveRouteAsync(c, "PV", pvId);
        await PayAndJournalAsync(c, pvId, method, payDate, post);
        return await NumberOfPvAsync(c, pvId) + (post ? " (journal posted)" : " (journal entry left as a draft)");
    }

    private static async Task PayAndJournalAsync(Ctx c, int pvId, string method, DateOnly payDate, bool post)
    {
        var reference = method switch
        {
            "BankTransfer" => $"TRF-{c.Rand.Next(100000, 999999)}",
            "Cheque" => $"CHQ-{c.Rand.Next(100000, 999999)}",
            "MobileMoney" => $"MM-{c.Rand.Next(100000, 999999)}",
            _ => null
        };
        Check(await c.Vouchers.MarkPaidAsync(pvId, method, payDate, reference, null, null, Payer(c)), "Recording the payment");

        // recording the payment may already have made the draft
        int jeId;
        await using (var db = await c.Factory.CreateDbContextAsync())
            jeId = await db.JournalEntries.AsNoTracking().Where(j => j.PVId == pvId && j.Status != "Reversed").Select(j => j.JEId).FirstOrDefaultAsync();
        if (jeId == 0)
        {
            var (created, newId) = await c.Accounting.CreateFromVoucherAsync(pvId, c.People.Payer);
            Check(created, "Creating the journal entry");
            jeId = newId;
        }
        if (post) Check(await c.Accounting.PostAsync(jeId, c.People.Poster), "Posting the journal entry");
    }

    // ================================================================== direct payment vouchers

    private static async Task<string> RunDirectAsync(Ctx c, Direct v)
    {
        var edit = await c.Vouchers.NewDirectEditAsync(Buyer(c)) ?? throw new InvalidOperationException("Cannot prepare a direct voucher.");
        edit.PVDate = v.Date;
        edit.LocationId = Office(c, v.Office);
        edit.PaymentMethod = v.Method;
        edit.Description = v.Description;
        edit.PayeeType = v.PayeeType;
        switch (v.PayeeType)
        {
            case "Employee": edit.PayeeUserId = c.People.ByEmail[v.Payee]; break;
            case "Supplier": edit.SupplierId = SupplierId(c, v.Payee); edit.InvoiceNumber = $"INV-{c.Rand.Next(100000, 999999)}"; edit.InvoiceDate = v.Date; break;
            default: edit.PayeeName = v.Payee; edit.PayeeReference = v.PayeeReference; break;
        }
        edit.Lines = v.Lines.Select((l, n) => new PvLineEdit
        {
            LineNumber = n + 1, SubBudgetLineId = SubLine(c, v.Project, l.Code, v.Date), Description = l.Description,
            Amount = ToSdgFor(v.Project, l.Amount), PaidQuantity = l.Quantity
        }).ToList();

        var (saved, pvId) = await c.Vouchers.SaveAsync(edit, Buyer(c));
        Check(saved, "Saving the direct voucher");

        // a direct voucher carries its own evidence: payroll sheet, distribution list, invoice or mission claim
        var (title, type) = v.PayeeType switch
        {
            "Supplier" => ("Invoice", "Invoice"),
            "Employee" => ("Per diem claim and mission report", "Receipt"),
            _ when v.Lines[0].Code is "F2" => ("Distribution list (signed)", "Other"),
            _ => ("Payroll / attendance sheet (signed)", "Other")
        };
        var pdf = DemoPdf.Make(title, [
            $"Project: {v.Project}",
            $"Office: {v.Office}",
            $"Date: {v.Date:dd MMM yyyy}",
            $"Paid to: {(v.PayeeType == "Employee" ? v.Payee.Split('@')[0] : v.Payee)}" + (v.PayeeReference is null ? "" : $"  ({v.PayeeReference})"),
            "",
            v.Description,
            .. v.Lines.Select(l => $"  - {l.Description}: {ToSdgFor(v.Project, l.Amount):N0} {Sdg}"),
            "",
            $"Total: {v.Lines.Sum(l => ToSdgFor(v.Project, l.Amount)):N0} {Sdg}",
            "",
            "Demo data - generated by the ERB demo tool, not a real document."
        ]);
        var fileName = $"{title.Split(' ')[0].Split('/')[0].ToLowerInvariant()}-{v.Date:yyyy-MM-dd}.pdf";
        Check(await c.Attachments.AddAsync("PV", pvId, type, new MemoryBrowserFile(fileName, pdf), c.People.Procurement), "Attaching the supporting document");

        Check(await c.Vouchers.SubmitAsync(pvId, Buyer(c), c.People.Budget), "Submitting the direct voucher");
        var number = await NumberOfPvAsync(c, pvId);
        if (v.Outcome == Outcome.InApproval) return $"{number} waiting for the budget approver";

        await ApproveRouteAsync(c, "PV", pvId);
        if (v.Outcome == Outcome.Approved) return $"{number} approved (committed, not yet paid)";

        var payDate = After(c, v.Date, 0, 2);
        await PayAndJournalAsync(c, pvId, v.Method, payDate, post: v.Outcome != Outcome.PaidUnposted);
        return $"{number} paid, journal posted";
    }

    /// <summary>A file in memory, handed to the attachment service as if it had been uploaded.</summary>
    private sealed class MemoryBrowserFile(string name, byte[] bytes) : Microsoft.AspNetCore.Components.Forms.IBrowserFile
    {
        public string Name => name;
        public DateTimeOffset LastModified => DateTimeOffset.Now;
        public long Size => bytes.Length;
        public string ContentType => "application/pdf";
        public Stream OpenReadStream(long maxAllowedSize = 512000, CancellationToken cancellationToken = default) => new MemoryStream(bytes, false);
    }

    /// <summary>A one-page A4 PDF with a title and lines of text (Helvetica), enough for a demo supporting document.</summary>
    private static class DemoPdf
    {
        public static byte[] Make(string title, IEnumerable<string> lines)
        {
            static string Esc(string s) => new string(s.Select(ch => ch < 32 || ch > 126 ? '?' : ch).ToArray())
                .Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");
            var text = new System.Text.StringBuilder();
            text.Append("BT /F2 16 Tf 56 780 Td (").Append(Esc("Demo NGO - " + title)).Append(") Tj ET\n");
            text.Append("56 770 m 539 770 l S\n");
            var y = 745;
            foreach (var line in lines)
            {
                text.Append("BT /F1 11 Tf 56 ").Append(y).Append(" Td (").Append(Esc(line)).Append(") Tj ET\n");
                y -= 17;
                if (y < 60) break;
            }
            var content = text.ToString();
            string[] objects =
            [
                "<< /Type /Catalog /Pages 2 0 R >>",
                "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
                "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 4 0 R /F2 5 0 R >> >> /Contents 6 0 R >>",
                "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
                "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold >>",
                $"<< /Length {content.Length} >>\nstream\n{content}endstream"
            ];
            var pdf = new System.Text.StringBuilder("%PDF-1.4\n");
            var offsets = new List<int>();
            for (var i = 0; i < objects.Length; i++)
            {
                offsets.Add(pdf.Length);
                pdf.Append(i + 1).Append(" 0 obj\n").Append(objects[i]).Append("\nendobj\n");
            }
            var xref = pdf.Length;
            pdf.Append("xref\n0 ").Append(objects.Length + 1).Append("\n0000000000 65535 f \n");
            foreach (var o in offsets) pdf.Append(o.ToString("D10")).Append(" 00000 n \n");
            pdf.Append("trailer\n<< /Size ").Append(objects.Length + 1).Append(" /Root 1 0 R >>\nstartxref\n").Append(xref).Append("\n%%EOF\n");
            return System.Text.Encoding.ASCII.GetBytes(pdf.ToString());
        }
    }
}
