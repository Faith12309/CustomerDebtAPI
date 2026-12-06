using System.Text.Json.Serialization;

namespace CustomerDebtAPI.Models
{
    public class User
    {
        public int Id { get; set; }

        public string Username { get; set; } = string.Empty;

        public string Password { get; set; } = string.Empty;

        public string Role { get; set; } = "Admin";

        // The store this user works for. Empty only for the Superadmin (the app owner).
        public int? StoreId { get; set; }

        // Where the "Forgot password" link is sent
        public string? Email { get; set; }

        // Reset link data. Only a hash of the link code is saved,
        // never the code itself. Hidden from the API (JsonIgnore).
        [JsonIgnore]
        public string? PasswordResetTokenHash { get; set; }

        [JsonIgnore]
        public DateTime? PasswordResetExpiry { get; set; }

        // True after the Admin creates the account or sets a new password for a Staff.
        // The Staff must choose their own password before using the system.
        [JsonIgnore]
        public bool MustChangePassword { get; set; }
    }
}
