namespace CustomerDebtAPI.Models
{
    public class SaleItem : IStoreOwned
    {
        public int Id { get; set; }

        // The store this row belongs to (filled in automatically)
        public int StoreId { get; set; }

        public int SaleId { get; set; }

        public Sale? Sale { get; set; }

        public int ProductId { get; set; }

        public Product? Product { get; set; }

        public int Quantity { get; set; }

        public decimal UnitPrice { get; set; }

        public decimal SubTotal { get; set; }
    }
}