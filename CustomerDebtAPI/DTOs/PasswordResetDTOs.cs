namespace CustomerDebtAPI.DTOs
{
    public class ForgotPasswordDTO
    {
        // Username or email
        public string Identifier { get; set; } = string.Empty;
    }

    public class ResetPasswordDTO
    {
        public string Token { get; set; } = string.Empty;

        public string NewPassword { get; set; } = string.Empty;
    }

    public class ChangePasswordDTO
    {
        public string CurrentPassword { get; set; } = string.Empty;

        public string NewPassword { get; set; } = string.Empty;
    }
}
