using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PrintTrack.Data;
using PrintTrack.Models;
using ClosedXML.Excel;
using System.Text;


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
                .Include(i => i.CategoryNavigation)
                .ToListAsync();
            return View("~/Views/Admin/Inventory/InventoryItems.cshtml", items);
        }

        //GET: Inventory/Create
        public IActionResult Create()
        {
            ViewBag.Categories = _context.Categories.ToList();
            ViewBag.LayerOptions = GetLayerOptions();
            return View("~/Views/Admin/Inventory/Create.cshtml");
        }
        //POST: Inventory/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(Inventory item)
        {
            // Validate that a valid category was selected
            if (item.CategoryID <= 0)
            {
                ModelState.AddModelError("CategoryID", "Please select a valid category.");
                ViewBag.Categories = _context.Categories.ToList();
                ViewBag.LayerOptions = GetLayerOptions();
                return View("~/Views/Admin/Inventory/Create.cshtml", item);
            }

            if (ModelState.IsValid)
            {
                item.DateAdded = DateTime.Now;

                // Get the category name from the Category table and set it
                var category = await _context.Categories.FirstOrDefaultAsync(c => c.CategoryID == item.CategoryID);
                if (category != null)
                {
                    item.Category = category.CategoryName;
                }

                if (item.ReorderLevel == 0)
                {
                    item.ReorderLevel = CalculateReorderLevel(item.Quantity);
                    item.IsReorderLevelManuallySet = false;
                }
                else
                {
                    item.IsReorderLevelManuallySet = true;
                }

                item.Status = CalculateSTatus(item.Quantity, item.ReorderLevel);

                _context.Inventory.Add(item);
                await _context.SaveChangesAsync();
                return RedirectToAction(nameof(InventoryItems));
            }

            ViewBag.Categories = _context.Categories.ToList();
            ViewBag.LayerOptions = GetLayerOptions();
            return View("~/Views/Admin/Inventory/Create.cshtml", item);
        }

        //GET: Inventory/Edit
        public async Task<IActionResult> Edit(int id)
        {
            var item = await _context.Inventory
                .Include(i => i.CategoryNavigation)
                .FirstOrDefaultAsync(i => i.ItemID == id);
    
            if (item == null)
            {
                return NotFound();
            }

            ViewBag.Categories = _context.Categories.ToList();
            ViewBag.LayerOptions = GetLayerOptions();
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
                // Validate that a valid category was selected
                if (item.CategoryID <= 0)
                {
                    ModelState.AddModelError("CategoryID", "Please select a valid category.");
                    ViewBag.Categories = _context.Categories.ToList();
                    ViewBag.LayerOptions = GetLayerOptions();
                    return View("~/Views/Admin/Inventory/Edit.cshtml", item);
                }

                // Verify the category exists in the database
                var categoryExists = await _context.Categories.AnyAsync(c => c.CategoryID == item.CategoryID);
                if (!categoryExists)
                {
                    ModelState.AddModelError("CategoryID", "Selected category does not exist.");
                    ViewBag.Categories = _context.Categories.ToList();
                    ViewBag.LayerOptions = GetLayerOptions();
                    return View("~/Views/Admin/Inventory/Edit.cshtml", item);
                }

                var category = await _context.Categories.FirstOrDefaultAsync(c => c.CategoryID == item.CategoryID);
                if (category != null)
                {
                    item.Category = category.CategoryName;  
                }
                else
                {
                    ModelState.AddModelError("CategoryID", "Selected category does not exist.");
                    ViewBag.Categories = _context.Categories.ToList();
                    ViewBag.LayerOptions = GetLayerOptions();
                    return View("~/Views/Admin/Inventory/Edit.cshtml", item);
                }

                try
                {
                    if (!item.IsReorderLevelManuallySet)
                    {
                        item.ReorderLevel = CalculateReorderLevel(item.Quantity);
                    }

                    item.Status = CalculateSTatus(item.Quantity, item.ReorderLevel);
                    _context.Inventory.Update(item);
                    await _context.SaveChangesAsync();
                    return RedirectToAction(nameof(InventoryItems));
                }
                catch (DbUpdateException ex)
                {
                    ModelState.AddModelError("", "Unable to save changes. Try again, and if the problem persists see your system administrator." + ex);
                    ViewBag.Categories = _context.Categories.ToList();
                    ViewBag.LayerOptions = GetLayerOptions();
                    return View("~/Views/Admin/Inventory/Edit.cshtml", item);
                }
            }

            ViewBag.Categories = _context.Categories.ToList();
            ViewBag.LayerOptions = GetLayerOptions();
            return View("~/Views/Admin/Inventory/Edit.cshtml", item);
        }

        //GET: Inventory/Delete
        public async Task<IActionResult> Delete(int id)
        {
            var item = await _context.Inventory.FindAsync(id);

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

        // Helper method: Get layer options based on category
      
        private Dictionary<string, List<string>> GetLayerOptions()
        {
            return new Dictionary<string, List<string>>()
            {
                { "Carbonless Paper", new List<string>
                {
                    "Top White",
                    "Middle Yellow",
                    "Middle Blue",
                    "Middle Green",
                    "Middle Pink",
                    "Bottom Yellow",
                    "Bottom Blue",
                    "Bottom Green",
                    "Bottom Pink"
                }},
                { "Bond Paper", new List<string>() }
            };
        }


        [HttpGet]
        public async Task<IActionResult> ExportInventoryToExcel()
        {   
            var inventoryItems = await _context.Inventory.Include(i => i.CategoryNavigation).ToListAsync();
            using (var workbook = new XLWorkbook())
            {
                var worksheet = workbook.Worksheets.Add("Inventory");
                worksheet.Cell(1, 1).Value = "Item ID";
                worksheet.Cell(1, 2).Value = "Item Name";
                worksheet.Cell(1, 3).Value = "Category";
                worksheet.Cell(1, 4).Value = "Size";
                worksheet.Cell(1, 5).Value = "Color";
                worksheet.Cell(1, 6).Value = "Layer";
                worksheet.Cell(1, 7).Value = "Quantity";
                worksheet.Cell(1, 8).Value = "Unit";
                worksheet.Cell(1, 9).Value = "Unit Price";
                worksheet.Cell(1, 10).Value = "Reorder Level";
                worksheet.Cell(1, 11).Value = "Status";
                worksheet.Cell(1, 12).Value = "Date Added";
                for (int i = 0; i < inventoryItems.Count; i++)
                {
                    var item = inventoryItems[i];
                    worksheet.Cell(i + 2, 1).Value = item.ItemID;
                    worksheet.Cell(i + 2, 2).Value = item.ItemName;
                    worksheet.Cell(i + 2, 3).Value = item.Category ?? "";
                    worksheet.Cell(i + 2, 4).Value = item.Size ?? "N/A";
                    worksheet.Cell(i + 2, 5).Value = item.Color ?? "N/A";
                    worksheet.Cell(i + 2, 6).Value = item.Layer ?? "N/A";
                    worksheet.Cell(i + 2, 7).Value = item.Quantity;
                    worksheet.Cell(i + 2, 8).Value = item.Unit;
                    worksheet.Cell(i + 2, 9).Value = item.UnitPrice;
                    worksheet.Cell(i + 2, 10).Value = item.ReorderLevel;
                    worksheet.Cell(i + 2, 11).Value = item.Status ?? "N/A";
                    worksheet.Cell(i + 2, 12).Value = item.DateAdded.ToString("yyyy-MM-dd HH:mm:ss");
                }
                using (var stream = new MemoryStream())
                {
                    workbook.SaveAs(stream);
                    var contentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
                    var fileName = $"Inventory_{DateTime.Now:yyyyMMddHHmmss}.xlsx";
                    return File(stream.ToArray(), contentType, fileName);
                }
            }
        }

        [HttpGet]
        public async Task<IActionResult> ExportInventoryToCsv()
        {
            var inventoryItems = await _context.Inventory.Include(i => i.CategoryNavigation).ToListAsync();
            var csv = new StringBuilder();
            
            csv.AppendLine("Item ID,Item Name,Category,Size,Color,Layer,Quantity,Unit,Unit Price,Reorder Level,Status,Date Added");
            
            foreach (var item in inventoryItems)
            {
                csv.AppendLine($"\"{item.ItemID}\",\"{item.ItemName}\",\"{item.Category ?? ""}\",\"{item.Size ?? "N/A"}\",\"{item.Color ?? "N/A"}\",\"{item.Layer ?? "N/A"}\",\"{item.Quantity}\",\"{item.Unit}\",\"{item.UnitPrice}\",\"{item.ReorderLevel}\",\"{item.Status ?? "N/A"}\",\"{item.DateAdded:yyyy-MM-dd HH:mm:ss}\"");
            }

            var bytes = Encoding.UTF8.GetBytes(csv.ToString());
            return File(bytes, "text/csv", $"Inventory_{DateTime.Now:yyyyMMddHHmmss}.csv");
        }

        [HttpGet]
        public async Task<IActionResult> ExportInventoryToPdf(string status, string category)
        {
            var queryInventory = _context.Inventory
                .Include(i => i.CategoryNavigation)
                .AsQueryable();

            if (!string.IsNullOrEmpty(status))
            {
                queryInventory = queryInventory.Where(i => i.Status == status);
            }

            if (!string.IsNullOrEmpty(category))
            {
                queryInventory = queryInventory.Where(i => i.Category == category);
            }

            var inventoryItems = await queryInventory
                .OrderBy(i => i.ItemName)
                .ToListAsync();

            return new Rotativa.AspNetCore.ViewAsPdf("~/Views/Admin/InventoryReportPDF.cshtml", inventoryItems)
            {
                FileName = $"InventoryReport_{DateTime.Now:yyyyMMdd}.pdf",
                PageSize = Rotativa.AspNetCore.Options.Size.A4,
                PageOrientation = Rotativa.AspNetCore.Options.Orientation.Landscape,
                PageMargins = new Rotativa.AspNetCore.Options.Margins(20, 20, 40, 20),
                CustomSwitches = "--footer-center \"Page [page] of [topage]\" --footer-font-size \"10\" --footer-spacing 5 --footer-line"
            };
        }
    }
}
