namespace CustomerDebtAPI.Models
{
    public class Customer : IStoreOwned
    {
        public int Id { get; set; }

        // The store this row belongs to (filled in automatically)
        public int StoreId { get; set; }

        public string FullName { get; set; } = string.Empty;

        public string Address { get; set; } = string.Empty;

        public string ContactNumber { get; set; } = string.Empty;


        public string IdType { get; set; } = string.Empty;

        public string IdNumber { get; set; } = string.Empty;

        public string? IdImage { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.Now;

        // Archived customers are hidden from the lists but all their
        // past debts and sales stay in the records.
        public bool IsArchived { get; set; } = false;

        // Who checked the ID (the person at the counter) and when
        public string? IdVerifiedBy { get; set; }

        public DateTime? IdVerifiedAt { get; set; }
    }
}