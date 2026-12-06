namespace CustomerDebtAPI.Models
{
    // Anything that belongs to one store. The database only shows a user
    // the rows of their own store, and fills in StoreId when a row is added.
    public interface IStoreOwned
    {
        int StoreId { get; set; }
    }
}
