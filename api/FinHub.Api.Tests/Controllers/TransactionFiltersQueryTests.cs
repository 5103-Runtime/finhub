using FinHub.Api.DTOs.Transaction;

namespace FinHub.Api.Tests.Controllers;

[TestClass]
public sealed class TransactionFiltersQueryTests
{
    private static readonly Guid First = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid Second = Guid.Parse("00000000-0000-0000-0000-000000000002");
    private static readonly TransactionFiltersQuery Empty = new(null, null, false, null, null, null, null, null);

    [TestMethod]
    public void ToFilters_TurnsMissingIdsIntoEmptyLists()
    {
        TransactionFilters filters = Empty.ToFilters();

        Assert.AreEqual(0, filters.AccountIds.Count);
        Assert.AreEqual(0, filters.CategoryIds.Count);
    }

    [TestMethod]
    public void ToFilters_DropsBlankIds()
    {
        TransactionFiltersQuery query = Empty with
        {
            AccountId = [null, First, null],
            CategoryId = [null]
        };

        TransactionFilters filters = query.ToFilters();

        CollectionAssert.AreEqual(new[] { First }, filters.AccountIds.ToArray());
        Assert.AreEqual(0, filters.CategoryIds.Count);
    }

    [TestMethod]
    public void ToFilters_KeepsARepeatedIdOnce()
    {
        TransactionFiltersQuery query = Empty with
        {
            AccountId = [First, Second, First],
            CategoryId = [Second, Second]
        };

        TransactionFilters filters = query.ToFilters();

        CollectionAssert.AreEqual(new[] { First, Second }, filters.AccountIds.ToArray());
        CollectionAssert.AreEqual(new[] { Second }, filters.CategoryIds.ToArray());
    }

    [TestMethod]
    public void ToFilters_CopiesTheOtherFilters()
    {
        TransactionFiltersQuery query = new(
            null,
            null,
            true,
            new DateOnly(2026, 11, 1),
            new DateOnly(2026, 11, 30),
            -50m,
            50m,
            "coffee");

        TransactionFilters filters = query.ToFilters();

        Assert.IsTrue(filters.Uncategorized);
        Assert.AreEqual(new DateOnly(2026, 11, 1), filters.FromDate);
        Assert.AreEqual(new DateOnly(2026, 11, 30), filters.ToDate);
        Assert.AreEqual(-50m, filters.MinAmount);
        Assert.AreEqual(50m, filters.MaxAmount);
        Assert.AreEqual("coffee", filters.Search);
    }
}
