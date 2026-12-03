using FinHub.Api.DTOs.Transaction;

namespace FinHub.Api.Tests.Controllers;

[TestClass]
public sealed class TransactionFiltersTests
{
    [TestMethod]
    public void None_PassesValidation()
    {
        Assert.IsNull(TransactionFilters.None.Validate());
    }

    [TestMethod]
    public void FromDateAfterToDate_FailsValidation()
    {
        TransactionFilters filters = TransactionFilters.None with
        {
            FromDate = new DateOnly(2026, 11, 2),
            ToDate = new DateOnly(2026, 11, 1)
        };

        Assert.AreEqual("invalid_date_range", filters.Validate()?.ErrorCode);
    }

    [TestMethod]
    public void FromDateEqualToToDate_PassesValidation()
    {
        TransactionFilters filters = TransactionFilters.None with
        {
            FromDate = new DateOnly(2026, 11, 1),
            ToDate = new DateOnly(2026, 11, 1)
        };

        Assert.IsNull(filters.Validate());
    }

    [TestMethod]
    public void MinAmountAboveMaxAmount_FailsValidation()
    {
        TransactionFilters filters = TransactionFilters.None with { MinAmount = 10m, MaxAmount = 9.99m };

        Assert.AreEqual("invalid_amount_range", filters.Validate()?.ErrorCode);
    }

    [TestMethod]
    public void MinAmountEqualToMaxAmount_PassesValidation()
    {
        TransactionFilters filters = TransactionFilters.None with { MinAmount = 10m, MaxAmount = 10m };

        Assert.IsNull(filters.Validate());
    }

    [TestMethod]
    public void FiftyAccountAndCategoryIds_PassValidation()
    {
        TransactionFilters filters = TransactionFilters.None with
        {
            AccountIds = Ids(TransactionFilters.MaximumIds),
            CategoryIds = Ids(TransactionFilters.MaximumIds)
        };

        Assert.IsNull(filters.Validate());
    }

    [TestMethod]
    public void FiftyOneAccountIds_FailValidation()
    {
        TransactionFilters filters = TransactionFilters.None with
        {
            AccountIds = Ids(TransactionFilters.MaximumIds + 1)
        };

        Assert.AreEqual("too_many_filter_ids", filters.Validate()?.ErrorCode);
    }

    [TestMethod]
    public void FiftyOneCategoryIds_FailValidation()
    {
        TransactionFilters filters = TransactionFilters.None with
        {
            CategoryIds = Ids(TransactionFilters.MaximumIds + 1)
        };

        Assert.AreEqual("too_many_filter_ids", filters.Validate()?.ErrorCode);
    }

    [TestMethod]
    public void SearchOfOneHundredCharacters_PassesValidation()
    {
        TransactionFilters filters = TransactionFilters.None with
        {
            Search = "  " + new string('x', TransactionFilters.MaximumSearchLength) + "  "
        };

        Assert.IsNull(filters.Validate());
    }

    [TestMethod]
    public void SearchOverOneHundredCharacters_FailsValidation()
    {
        TransactionFilters filters = TransactionFilters.None with
        {
            Search = new string('x', TransactionFilters.MaximumSearchLength + 1)
        };

        Assert.AreEqual("search_too_long", filters.Validate()?.ErrorCode);
    }

    /// <summary>
    /// Creates the given number of distinct IDs.
    /// </summary>
    private static Guid[] Ids(int count) =>
        [.. Enumerable.Range(0, count).Select(_ => Guid.NewGuid())];
}
