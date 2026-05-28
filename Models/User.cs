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
    }
}
