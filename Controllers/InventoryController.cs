using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PrintTrack.Data;
using PrintTrack.Models;

namespace PrintTrack.Controllers
{
    [Authorize(Roles = "Admin")]
    public class InventoryController : Controller
    {
        private readonly ApplicationDBContext _context;

        public InventoryController(ApplicationDBContext context)
        {
            _context = context;
        }

        public async Task<IActionResult> InventoryItems()
        {
            var items = await _context.Inventory
                .Include(i => i.Category)
                .ToListAsync();
            return View("~/Views/Admin/Inventory/InventoryItems.cshtml", items);
        }

        //GET: Inventory/Create
        public IActionResult Create()
        {
            ViewBag.Categories = _context.Categories.ToList();
            return View("~/Views/Admin/Inventory/Create.cshtml");
        }

        //POST: Inventory/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(Inventory item)
        {
            if (ModelState.IsValid)
            {

                item.DateAdded = DateTime.Now;
                                
                item.ReorderLevel = CalculateReorderLevel(item.Quantity);
                item.Status = CalculateSTatus(item.Quantity, item.ReorderLevel);

                _context.Inventory.Add(item);
                await _context.SaveChangesAsync();
                return RedirectToAction(nameof(InventoryItems));
            }

            return View("~/Views/Admin/Inventory/Create.cshtml", item);
        }

        //GET: Inventory/Edit
        public async Task<IActionResult> Edit(int id)
        {
            var item = await _context.Inventory
                .Include(i => i.Category)
                .FirstOrDefaultAsync(i => i.ItemID == id);
    
            if (item == null)
            {
                return NotFound();
            }

            return View("~/Views/Admin/Inventory/Edit.cshtml", item);
        }

        //POST: Inventory/Edit
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, Inventory item)
        {
            if (id != item.ItemID)
            {
                return NotFound();
            }

            if (ModelState.IsValid)
            {
              item.ReorderLevel = CalculateReorderLevel(item.Quantity);
              item.Status = CalculateSTatus(item.Quantity, item.ReorderLevel);
                _context.Inventory.Update(item);
                await _context.SaveChangesAsync();
                return RedirectToAction(nameof(InventoryItems));
            }

            return View("~/Views/Admin/Inventory/Edit.cshtml", item);
        }

        //GET: Inventory/Delete
        public async Task<IActionResult> Delete(int id)
        {
            var item = await _context.Inventory.FirstOrDefaultAsync(i => i.ItemID == id);
            if (item == null)
            {
                return NotFound();
            }

            return View("~/Views/Admin/Inventory/Delete.cshtml", item);
        }

        //POST: Inventory/Delete
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            var item = await _context.Inventory.FindAsync(id);

            if (item != null)
            {
                _context.Inventory.Remove(item);
                await _context.SaveChangesAsync();
            }

            return RedirectToAction(nameof(InventoryItems));
        }


        private int CalculateReorderLevel(int quantity)
        {
            return (int)Math.Ceiling(quantity * 0.20);
        }

        public string CalculateSTatus(int quantity, int reorderLevel)
        {
            if (quantity == 0)
            {
                return "Out of Stock";
            }
            else if (quantity <= reorderLevel)
            {
                return "Low Stock";
            }
            else
            {
                return "Active";
            }

        }
    }
}
