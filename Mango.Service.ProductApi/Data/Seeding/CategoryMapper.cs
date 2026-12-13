namespace Mango.Service.ProductApi.Data.Seeding;

/// <summary>
/// Maps DummyJSON product categories to Mango_Product CategoryName values.
/// </summary>
public static class CategoryMapper
{
    private static readonly IReadOnlyDictionary<string, string> CategoryMap =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["beauty"] = "Beauty & Personal Care",
            ["fragrances"] = "Beauty & Personal Care",
            ["skin-care"] = "Beauty & Personal Care",

            ["laptops"] = "Electronics",
            ["smartphones"] = "Electronics",
            ["tablets"] = "Electronics",
            ["mobile-accessories"] = "Electronics",

            ["mens-shirts"] = "Fashion",
            ["mens-shoes"] = "Fashion",
            ["tops"] = "Fashion",
            ["womens-dresses"] = "Fashion",
            ["womens-shoes"] = "Fashion",

            ["mens-watches"] = "Accessories",
            ["sunglasses"] = "Accessories",
            ["womens-bags"] = "Accessories",
            ["womens-jewellery"] = "Accessories",
            ["womens-watches"] = "Accessories",

            ["furniture"] = "Home & Kitchen",
            ["home-decoration"] = "Home & Kitchen",
            ["kitchen-accessories"] = "Home & Kitchen",

            ["groceries"] = "Groceries",
            ["sports-accessories"] = "Sports",
            ["motorcycle"] = "Automotive",
            ["vehicle"] = "Automotive"
        };

    public static string Map(string? dummyCategory)
    {
        if (string.IsNullOrWhiteSpace(dummyCategory))
        {
            return "General";
        }

        if (CategoryMap.TryGetValue(dummyCategory.Trim(), out var mapped))
        {
            return mapped;
        }

        return "General";
    }
}

