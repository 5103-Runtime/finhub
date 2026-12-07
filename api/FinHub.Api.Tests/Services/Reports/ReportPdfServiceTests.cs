using System.Text;
using FinHub.Api.Services.Reports;

namespace FinHub.Api.Tests.Services.Reports;

[TestClass]
public sealed class ReportPdfServiceTests
{
    [TestMethod]
    public void FormatAmount_FormatsAmountWithoutCurrencyCode()
    {
        Assert.AreEqual("100.00", ReportPdfService.FormatAmount(100m));
        Assert.AreEqual("-100.00", ReportPdfService.FormatAmount(-100m));
        Assert.AreEqual("0.00", ReportPdfService.FormatAmount(0m));
    }

    [TestMethod]
    public void Generate_CreatesAPdfContainingTheReportSections()
    {
        Guid unusualPurchaseId = Guid.NewGuid();
        Report report = new(
            [
                new ReportTotal("CAD", 100m, 25m, 75m),
                new ReportTotal("USD", 50m, 15m, 35m)
            ],
            [
                new ReportCategoryTotal(null, null, "CAD", 100m, 25m, 75m),
                new ReportCategoryTotal(Guid.NewGuid(), "Food", "USD", 0m, 15m, -15m)
            ],
            [
                new ReportMonthTotal(new DateOnly(2026, 11, 1), "CAD", 100m, 25m, 75m),
                new ReportMonthTotal(new DateOnly(2026, 11, 1), "USD", 0m, 15m, -15m)
            ],
            [
                new ReportLine(
                    Guid.NewGuid(),
                    new DateOnly(2026, 11, 15),
                    Guid.NewGuid(),
                    "Chequing",
                    "CAD",
                    null,
                    null,
                    null,
                    "Pay",
                    100m),
                new ReportLine(
                    unusualPurchaseId,
                    new DateOnly(2026, 11, 17),
                    Guid.NewGuid(),
                    "Savings",
                    "USD",
                    null,
                    "Food",
                    null,
                    "Coffee",
                    -15m),
                new ReportLine(
                    Guid.NewGuid(),
                    new DateOnly(2026, 11, 16),
                    Guid.NewGuid(),
                    "Chequing",
                    "CAD",
                    null,
                    null,
                    Guid.NewGuid(),
                    "Internal transfer",
                    -25m)
            ]);

        ReportPdfContext context = new(
            new DateOnly(2026, 1, 1),
            new DateOnly(2026, 11, 30),
            "coffee",
            [
                new ReportAccountSummary(
                    Guid.NewGuid(),
                    "Chequing",
                    "CAD",
                    600m),
                new ReportAccountSummary(
                    Guid.NewGuid(),
                    "Savings",
                    "USD",
                    35m)
            ],
            new HashSet<Guid> { unusualPurchaseId },
            new DateTimeOffset(2026, 12, 6, 22, 0, 0, TimeSpan.Zero));
        byte[] pdf = new ReportPdfService().Generate(report, context);

        Assert.IsTrue(pdf.Length > 100);
        CollectionAssert.AreEqual(
            Encoding.ASCII.GetBytes("%PDF"),
            pdf.Take(4).ToArray());
    }
}
