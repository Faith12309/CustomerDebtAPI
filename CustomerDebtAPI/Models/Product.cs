using CustomerDebtAPI.Models;

public class Product : IStoreOwned
{
    public int Id { get; set; }

    // The store this row belongs to (filled in automatically)
    public int StoreId { get; set; }

    public string Name { get; set; } = "";

    public string Category { get; set; } = "";

    public decimal Price { get; set; }

    public int Stock { get; set; }

    public string Unit { get; set; } = "";

    // Optional size or variant, for example "24g", "300g" or "1L"
    public string Size { get; set; } = "";

    public bool IsActive { get; set; } = true;

    public ICollection<DebtItem> DebtItems { get; set; } = new List<DebtItem>();
}