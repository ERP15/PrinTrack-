using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PrintTrack.Models
{
    public class User
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public int Id { get; set; }
        [Required]
        public string user_email { get; set; } = null!;
        [Required]
        public string username { get; set; } = null!;
        [Required]
        public string password { get; set; } = null!;
        [Required]
        public string user_role { get; set; } = "user";

        public string? passwordResetToken { get; set; }

        public DateTime? passwordResetTokenExpiration { get; set; }

        public bool IsMFARequired { get; set; } = true;    
        public MFASettings? MFASettings { get; set; }

    }
}
