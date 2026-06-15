using System.ComponentModel.DataAnnotations;
namespace PrintTrack.Models
{
    public class ResetPasswordViewModel
    {
        [Required]
        [EmailAddress]
        public string user_email { get; set; } = null!;
        [Required]
        public string token { get; set; } = null!;

        [Required]
        [MinLength(6, ErrorMessage = "Password must be at least 6 characters.")]
        [DataType(DataType.Password)]
        public string password { get; set; } = null!;

        [Required]
        [Compare("password", ErrorMessage = "Passwords do not match.")]
        [DataType(DataType.Password)]
        public string confirmPassword { get; set; } = null!;
    }
}
