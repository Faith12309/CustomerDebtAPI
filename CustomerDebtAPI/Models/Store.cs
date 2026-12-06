namespace CustomerDebtAPI.Models
{
    // One store (one customer of the app). Every store has its own Admin, Staff,
    // products, categories, customers, debts and sales.
    public class Store
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";

        // An inactive store cannot log in. Its data is kept.
        public bool IsActive { get; set; } = true;

        public DateTime CreatedAt { get; set; } = DateTime.Now;
    }
}
