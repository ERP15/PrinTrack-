using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PrintTrack.Models
{
    [Table("activitylogs")]
    public class AuditLog
    {
        [Key]
        [Column("LogID")]
        public int LogId { get; set; }

        [Column("Id")]
        public int? UserId { get; set; }

        [Column("Action")]
        public string? Action { get; set; }

        [Column("DateTime")]
        public DateTime DateTime { get; set; }

        public User? User { get; set; }
    }
}
