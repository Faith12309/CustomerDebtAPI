namespace CustomerDebtAPI.DTOs
{
    // Superadmin creates a store together with its first Admin
    public class StoreCreateDTO
    {
        public string StoreName { get; set; } = "";

        public string AdminUsername { get; set; } = "";

        public string AdminEmail { get; set; } = "";

        // Temporary password. The new Admin must choose their own at the first login.
        public string AdminPassword { get; set; } = "";
    }

    public class StoreUpdateDTO
    {
        public string Name { get; set; } = "";

        public bool IsActive { get; set; } = true;
    }
}
