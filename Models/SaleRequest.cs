using System.Collections.Generic;

namespace PrintTrack.Models
{
    public class SaleRequest
    {
        public decimal GrandTotal { get; set; }
        public List<SalesDetails> CartItems { get; set; } = new List<SalesDetails>();
    }
}