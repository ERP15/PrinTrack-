using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PrintTrack.Models
{
    public class Sales
    {
        [Key]
        public int SaleID { get; set; }

        [Required(ErrorMessage = "Transaction date is required.")]


        public DateTime TransactionDate { get; set; }

        [Required(ErrorMessage = "Total amount is required.")]
        [Range(0.01, 999999.99, ErrorMessage = "Total amount must be greater than 0.")]
        public decimal TotalAmount { get; set; }

        [Required(ErrorMessage = "Processed by is required.")]
        public int ProcessedBy { get; set; }

        public User? ProcessedByUser { get; set; }

        [Required(ErrorMessage = "Payment method is required.")]
        [StringLength(50, ErrorMessage = "Payment method cannot exceed 50 characters.")]
        public string PaymentMethod { get; set; }

        //if payment method is "Credit", then ClientName and DueDate are required
        public string? ClientName { get; set; }

        public DateTime? DueDate { get; set; }

        [StringLength(20)]
        public string PaymentStatus { get; set; } = "Unpaid"; // Default to "Unpaid"

        public ICollection<SalesDetails> SalesDetails { get; set; }

    }
}
