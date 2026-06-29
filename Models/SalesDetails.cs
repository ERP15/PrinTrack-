using System;
using System.ComponentModel.DataAnnotations;
namespace PrintTrack.Models
{
    public class SalesDetails
    {
        [Key]
        public int SalesDetailID { get; set; }
        [Required(ErrorMessage = "Sale ID is required.")]
        public int SaleID { get; set; }
        [Required(ErrorMessage = "Item ID is required.")]
        public int ItemID { get; set; }
        [Required(ErrorMessage = "Quantity is required.")]
        [Range(1, int.MaxValue, ErrorMessage = "Quantity must be at least 1.")]
        public int Quantity { get; set; }
        [Required(ErrorMessage = "Unit price is required.")]
        [Range(0.01, 999999.99, ErrorMessage = "Unit price must be greater than 0.")]
        public decimal UnitPrice { get; set; }

        public decimal SubTotal { get; set; }

        public Sales Sale { get; set; }

        public Inventory Item { get; set; }
    }
}
