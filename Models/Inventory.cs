using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PrintTrack.Models
{
    public class Inventory
    {
        [Key]
        public int ItemID { get; set; }

        [Required(ErrorMessage = "Item name is required.")]
        [StringLength(100, MinimumLength = 3, ErrorMessage = "Item name must be between 3 and 100 characters.")]
        public string ItemName { get; set; }

        [StringLength(50, ErrorMessage = "Category cannot exceed 50 characters.")]
        public string Category { get; set; }

        [Required(ErrorMessage = "Quantity is required.")]
        [Range(0, 999999, ErrorMessage = "Quantity must be between 0 and 999,999.")]
        public int Quantity { get; set; }

        [StringLength(50, ErrorMessage = "Unit cannot exceed 50 characters.")]
        public string Unit { get; set; }

        [Required(ErrorMessage = "Unit price is required.")]
        [Range(0.01, 999999.99, ErrorMessage = "Unit price must be between 0.01 and 999,999.99.")]
        [Column(TypeName = "decimal(18,2)")]
        public decimal UnitPrice { get; set; }

        [Required(ErrorMessage = "Reorder level is required.")]
        [Range(0, 999999, ErrorMessage = "Reorder level must be between 0 and 999,999.")]
        public int ReorderLevel { get; set; }

        [StringLength(20, ErrorMessage = "Status cannot exceed 20 characters.")]
        [RegularExpression(@"^(Active|Inactive|Discontinued|Low Stock)$", ErrorMessage = "Status must be Active, Inactive, Discontinued, or Low Stock.")]
        public string? Status { get; set; }

        [Required]
        public DateTime DateAdded { get; set; }
    }
}
