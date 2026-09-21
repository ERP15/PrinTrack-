using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PrintTrack.Models
{
    public class SalesDetails
    {
        [Key]
        public int SalesDetailID { get; set; }
        
        [Required(ErrorMessage = "Sale ID is required.")]
        public int SaleID { get; set; }
        
        // MODIFIED: Make ItemID nullable for services (they won't reference inventory)
        [ForeignKey(nameof(Item))]
        public int? ItemID { get; set; }
        
        [Required(ErrorMessage = "Quantity is required.")]
        [Range(1, int.MaxValue, ErrorMessage = "Quantity must be at least 1.")]
        public int Quantity { get; set; }
        
        [Required(ErrorMessage = "Unit price is required.")]
        [Range(0.01, 999999.99, ErrorMessage = "Unit price must be greater than 0.")]
        public decimal UnitPrice { get; set; }

        public decimal SubTotal { get; set; }

        // NEW: Add service type property
        [StringLength(50)]
        public string? ServiceType { get; set; } // Retail, Printing, Photocopy, Lamination

        // NEW: Store printing details as JSON or separate properties
        [StringLength(500)]
        public string? ServiceDetails { get; set; } // JSON string for printing specs

        public Sales Sale { get; set; }

        // MODIFIED: Make Item nullable since services won't have items
        public Inventory? Item { get; set; }
    }
}
