namespace CustomerDebtAPI.Models
{
    // A product category that the Admin manages (for example "Beverages").
    // Products keep the category name, so renaming a category also renames it on its products.
    public class Category
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";
    }
}
