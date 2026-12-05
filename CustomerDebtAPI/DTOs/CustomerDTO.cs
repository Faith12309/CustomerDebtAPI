using System.ComponentModel.DataAnnotations;

namespace CustomerDebtAPI.DTOs
{
    public class CustomerDTO
    {
        [Required(ErrorMessage = "Full name is required.")]
        [StringLength(100)]
        public string FullName { get; set; } = string.Empty;

        [Required(ErrorMessage = "Address is required.")]
        [StringLength(255)]
        public string Address { get; set; } = string.Empty;

        [Required(ErrorMessage = "Contact number is required.")]
        [StringLength(11, MinimumLength = 11, ErrorMessage = "Contact number must be 11 digits.")]
        public string ContactNumber { get; set; } = string.Empty;

        [Required(ErrorMessage = "ID type is required.")]
        public string IdType { get; set; } = string.Empty;

        [Required(ErrorMessage = "ID number is required.")]
        public string IdNumber { get; set; } = string.Empty;

        [Required(ErrorMessage = "Valid ID image is required.")]
        public string IdImage { get; set; } = string.Empty;

        // The staff member ticked "I checked the ID and it matches the details"
        public bool IdVerified { get; set; }
    }
}