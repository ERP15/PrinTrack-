using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PrintTrack.Data;
using PrintTrack.Models;
using PrintTrack.Services;
using ClosedXML.Excel;
using System.Text;


namespace PrintTrack.Controllers
{
    [Authorize(Roles = "Admin")]
    public class InventoryController : Controller
    {
        private const int MaxAuditActionLength = 255;
        private const int MaxMovementItemNameLength = 100;

        private readonly ApplicationDBContext _context;

        public InventoryController(ApplicationDBContext context)
        {
            _context = context;
        }

        private bool TryGetCurrentUserId(out int userId)
        {
            var userIdClaim = User.FindFirst("UserId")?.Value;
            return int.TryParse(userIdClaim, out userId);
        }

        private static string Truncate(string value, int maxLength)
        {
            if (string.IsNullOrEmpty(value) || value.Length <= maxLength)
            {
                return value;
            }

            return value.Substring(0, maxLength);
        }

        private List<Category> GetOrderedCategories()
        {
            var categories = _context.Categories.AsNoTracking().ToList();
            return categories
                .OrderBy(c =>
                {
                    var normalized = PaperVariantCatalog.NormalizeCategoryName(c.CategoryName);
                    for (var idx = 0; idx < PaperVariantCatalog.StandardCategories.Count; idx++)
                    {
                        if (string.Equals(PaperVariantCatalog.StandardCategories[idx], normalized, StringComparison.OrdinalIgnoreCase))
                        {
                            return idx;
                        }
                    }
                    return PaperVariantCatalog.StandardCategories.Count;
                })
                .ThenBy(c => c.CategoryName)
                .ToList();
        }

        private void PopulateVariantViewBags()
        {
            ViewBag.Categories = GetOrderedCategories();
            ViewBag.PaperVariantCatalog = PaperVariantCatalog.GetClientCatalogPayload();
        }

        private async Task<Inventory?> FindDuplicateVariantAsync(
            int categoryId,
            NormalizedPaperVariant variant,
            int? excludedItemId)
        {
            if (string.IsNullOrWhiteSpace(variant.VariantKey))
            {
                return null;
            }

            var byKey = await _context.Inventory
                .AsNoTracking()
                .FirstOrDefaultAsync(i =>
                    i.VariantKey == variant.VariantKey &&
                    (!excludedItemId.HasValue || i.ItemID != excludedItemId.Value));

            if (byKey != null)
            {
                return byKey;
            }

            var sameCategoryItems = await _context.Inventory
                .AsNoTracking()
                .Where(i =>
                    i.CategoryID == categoryId &&
                    (!excludedItemId.HasValue || i.ItemID != excludedItemId.Value))
                .ToListAsync();

            return sameCategoryItems.FirstOrDefault(existing =>
                string.Equals(
                    PaperVariantCatalog.BuildVariantKey(
                        variant.CategoryName,
                        existing.Size,
                        existing.Layer,
                        existing.Color),
                    variant.VariantKey,
                    StringComparison.OrdinalIgnoreCase));
        }

        private void RecordStockAudit(
            int? itemId,
            int displayItemId,
            string itemDisplayName,
            int userId,
            string changeType,
            int previousQuantity,
            int newQuantity,
            string reason,
            DateTime timestamp,
            object? beforeValues = null,
            object? afterValues = null)
        {
            _context.StockMovements.Add(new StockMovement
            {
                ItemID = itemId,
                ItemName = Truncate(itemDisplayName, MaxMovementItemNameLength),
                UserId = userId,
                SaleID = null,
                ChangeType = changeType,
                PreviousQuantity = previousQuantity,
                NewQuantity = newQuantity,
                QuantityChange = newQuantity - previousQuantity,
                Reason = reason,
                CreatedAt = timestamp
            });

            var actionSummary = changeType switch
            {
                "Create" => $"Created inventory item \"{itemDisplayName}\" (ID {displayItemId}): qty {previousQuantity} -> {newQuantity}. Reason: {reason}",
                "Adjustment" => $"Adjusted stock for \"{itemDisplayName}\" (ID {displayItemId}): qty {previousQuantity} -> {newQuantity}. Reason: {reason}",
                "Edit" => $"Edited inventory item \"{itemDisplayName}\" (ID {displayItemId}): qty {previousQuantity} -> {newQuantity}. Reason: {reason}",
                "Delete" => $"Deleted inventory item \"{itemDisplayName}\" (ID {displayItemId}): qty {previousQuantity} -> {newQuantity}. Reason: {reason}",
                _ => $"Updated inventory item \"{itemDisplayName}\" (ID {displayItemId}): qty {previousQuantity} -> {newQuantity}. Reason: {reason}"
            };

            _context.AuditLogs.Add(AuditLogHelper.CreateEntry(
                actor: User,
                action: Truncate(actionSummary, MaxAuditActionLength),
                entityType: "Inventory",
                entityId: displayItemId.ToString(),
                reason: reason,
                beforeValues: beforeValues,
                afterValues: afterValues,
                timestamp: timestamp,
                explicitUserId: userId));
        }

        public async Task<IActionResult> InventoryItems()
        {
            var items = await _context.Inventory
                .Include(i => i.CategoryNavigation)
                .OrderBy(i => i.Category)
                .ThenBy(i => i.Size)
                .ThenBy(i => i.Layer)
                .ThenBy(i => i.Color)
                .ThenBy(i => i.ItemName)
                .ToListAsync();
            return View("~/Views/Admin/Inventory/InventoryItems.cshtml", items);
        }

        //GET: Inventory/Create
        public IActionResult Create()
        {
            PopulateVariantViewBags();
            return View("~/Views/Admin/Inventory/Create.cshtml");
        }

        //POST: Inventory/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(Inventory item)
        {
            if (!TryGetCurrentUserId(out var currentUserId))
            {
                return Forbid();
            }

            // Validate that a valid category was selected
            Category? category = null;
            if (item.CategoryID <= 0)
            {
                ModelState.AddModelError("CategoryID", "Please select a valid category.");
            }
            else
            {
                category = await _context.Categories.FirstOrDefaultAsync(c => c.CategoryID == item.CategoryID);
                if (category == null)
                {
                    ModelState.AddModelError("CategoryID", "Selected category does not exist.");
                }
            }

            NormalizedPaperVariant? normalizedVariant = null;
            if (category != null)
            {
                if (!PaperVariantCatalog.ValidateAndNormalize(
                        category.CategoryName,
                        item.Size,
                        item.Layer,
                        item.Color,
                        out var validated,
                        out var variantErrors))
                {
                    foreach (var (field, message) in variantErrors)
                    {
                        ModelState.AddModelError(field, message);
                    }
                }
                else
                {
                    normalizedVariant = validated;
                    item.Category = validated.CategoryName;
                    item.Size = validated.Size;
                    item.Layer = validated.Layer;
                    item.Color = validated.Color;
                    item.VariantKey = validated.VariantKey;

                    if (string.IsNullOrWhiteSpace(item.ItemName) && !string.IsNullOrWhiteSpace(validated.SuggestedItemName))
                    {
                        item.ItemName = validated.SuggestedItemName;
                        ModelState.Remove(nameof(item.ItemName));
                    }
                }
            }

            if (ModelState.IsValid && category != null && normalizedVariant != null)
            {
                var duplicateItem = await FindDuplicateVariantAsync(item.CategoryID, normalizedVariant, excludedItemId: null);
                if (duplicateItem != null)
                {
                    ModelState.AddModelError(
                        string.Empty,
                        $"Duplicate paper variant: {normalizedVariant.SuggestedItemName} already exists (Item #{duplicateItem.ItemID} - \"{duplicateItem.ItemName}\"). Update the existing variant instead of creating a duplicate.");
                }
            }

            if (ModelState.IsValid && category != null && normalizedVariant != null)
            {
                var now = DateTime.Now;
                item.DateAdded = now;
                item.ItemName = item.ItemName.Trim();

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

                await using var transaction = await _context.Database.BeginTransactionAsync();
                try
                {
                    var duplicateInTx = await FindDuplicateVariantAsync(item.CategoryID, normalizedVariant, excludedItemId: null);
                    if (duplicateInTx != null)
                    {
                        await transaction.RollbackAsync();
                        ModelState.AddModelError(
                            string.Empty,
                            $"Duplicate paper variant: {normalizedVariant.SuggestedItemName} already exists (Item #{duplicateInTx.ItemID} - \"{duplicateInTx.ItemName}\"). Update the existing variant instead of creating a duplicate.");
                        PopulateVariantViewBags();
                        return View("~/Views/Admin/Inventory/Create.cshtml", item);
                    }

                    _context.Inventory.Add(item);
                    await _context.SaveChangesAsync();

                    var displayName = PaperVariantCatalog.FormatDisplayName(item);
                    RecordStockAudit(
                        item.ItemID,
                        item.ItemID,
                        displayName,
                        currentUserId,
                        "Create",
                        0,
                        item.Quantity,
                        "Initial stock creation",
                        now,
                        beforeValues: null,
                        afterValues: new
                        {
                            item.ItemName,
                            Variant = PaperVariantCatalog.FormatVariantSummary(item),
                            item.Category,
                            item.Size,
                            item.Layer,
                            item.Color,
                            item.VariantKey,
                            item.Quantity,
                            item.Unit,
                            item.UnitPrice,
                            item.ReorderLevel,
                            item.Status
                        });

                    await _context.SaveChangesAsync();
                    await transaction.CommitAsync();

                    TempData["SuccessMessage"] = $"Item \"{displayName}\" has been added successfully.";
                    return RedirectToAction(nameof(InventoryItems));
                }
                catch (DbUpdateException)
                {
                    await transaction.RollbackAsync();

                    var existingAfterConflict = await FindDuplicateVariantAsync(item.CategoryID, normalizedVariant, excludedItemId: null);
                    if (existingAfterConflict != null)
                    {
                        ModelState.AddModelError(
                            string.Empty,
                            $"Duplicate paper variant: {normalizedVariant.SuggestedItemName} already exists (Item #{existingAfterConflict.ItemID} - \"{existingAfterConflict.ItemName}\").");
                    }
                    else
                    {
                        ModelState.AddModelError("", "Unable to save the inventory item. Please try again.");
                    }
                }
            }

            PopulateVariantViewBags();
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

            var effectiveCategory = item.CategoryNavigation?.CategoryName ?? item.Category;
            item.Category = PaperVariantCatalog.NormalizeCategoryName(effectiveCategory);

            // Normalize legacy combined Carbonless Paper layer value (e.g., "Top White") for dropdown preselection
            if (item.Category == PaperVariantCatalog.CarbonlessPaper &&
                !string.IsNullOrWhiteSpace(item.Layer) &&
                string.IsNullOrWhiteSpace(item.Color))
            {
                var parts = item.Layer.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 2)
                {
                    item.Layer = parts[0];
                    item.Color = parts[1];
                }
            }

            PopulateVariantViewBags();
            ViewBag.OriginalQuantity = item.Quantity;
            return View("~/Views/Admin/Inventory/Edit.cshtml", item);
        }

        //POST: Inventory/Edit
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, Inventory item, int? originalQuantity)
        {
            if (id != item.ItemID)
            {
                return NotFound();
            }

            if (!TryGetCurrentUserId(out var currentUserId))
            {
                return Forbid();
            }

            if (item.CategoryID <= 0)
            {
                ModelState.AddModelError("CategoryID", "Please select a valid category.");
            }

            Category? category = null;
            if (item.CategoryID > 0)
            {
                category = await _context.Categories.FirstOrDefaultAsync(c => c.CategoryID == item.CategoryID);
                if (category == null)
                {
                    ModelState.AddModelError("CategoryID", "Selected category does not exist.");
                }
            }

            NormalizedPaperVariant? normalizedVariant = null;
            if (category != null)
            {
                if (!PaperVariantCatalog.ValidateAndNormalize(
                        category.CategoryName,
                        item.Size,
                        item.Layer,
                        item.Color,
                        out var validated,
                        out var variantErrors))
                {
                    foreach (var (field, message) in variantErrors)
                    {
                        ModelState.AddModelError(field, message);
                    }
                }
                else
                {
                    normalizedVariant = validated;
                }
            }

            await using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                // Lock the inventory row so concurrent sales and manual edits cannot overwrite each other
                var existingItem = await _context.Inventory
                    .FromSqlRaw("SELECT * FROM `Inventory` WHERE `ItemID` = {0} FOR UPDATE", id)
                    .AsTracking()
                    .FirstOrDefaultAsync();

                if (existingItem == null)
                {
                    await transaction.RollbackAsync();
                    return NotFound();
                }

                // Preserve display-only values if we need to return the view
                item.Category = PaperVariantCatalog.NormalizeCategoryName(category?.CategoryName ?? existingItem.Category);
                item.Status = existingItem.Status;

                // Prevent stale edits from overwriting concurrent stock deductions/changes
                if (originalQuantity.HasValue && existingItem.Quantity != originalQuantity.Value)
                {
                    await transaction.RollbackAsync();
                    ModelState.AddModelError(string.Empty,
                        $"Stock quantity changed while you were editing (current quantity is {existingItem.Quantity}). Please review and resubmit.");
                    item.Quantity = existingItem.Quantity;
                    PopulateVariantViewBags();
                    ViewBag.OriginalQuantity = existingItem.Quantity;
                    return View("~/Views/Admin/Inventory/Edit.cshtml", item);
                }

                var previousQuantity = existingItem.Quantity;
                var previousReorderLevel = existingItem.ReorderLevel;
                var previousStatus = existingItem.Status;
                var quantityChanged = item.Quantity != previousQuantity;

                if (ModelState.IsValid && category != null && normalizedVariant != null)
                {
                    var duplicateItem = await FindDuplicateVariantAsync(item.CategoryID, normalizedVariant, excludedItemId: existingItem.ItemID);
                    if (duplicateItem != null)
                    {
                        ModelState.AddModelError(
                            string.Empty,
                            $"Duplicate paper variant: {normalizedVariant.SuggestedItemName} already exists (Item #{duplicateItem.ItemID} - \"{duplicateItem.ItemName}\").");
                    }
                }

                if (!ModelState.IsValid || category == null || normalizedVariant == null)
                {
                    await transaction.RollbackAsync();
                    PopulateVariantViewBags();
                    ViewBag.OriginalQuantity = existingItem.Quantity;
                    return View("~/Views/Admin/Inventory/Edit.cshtml", item);
                }

                var beforeValues = new
                {
                    existingItem.ItemName,
                    Variant = PaperVariantCatalog.FormatVariantSummary(existingItem),
                    existingItem.Category,
                    existingItem.Size,
                    existingItem.Layer,
                    existingItem.Color,
                    existingItem.VariantKey,
                    existingItem.Quantity,
                    existingItem.Unit,
                    existingItem.UnitPrice,
                    existingItem.ReorderLevel,
                    existingItem.IsReorderLevelManuallySet,
                    existingItem.Status
                };

                existingItem.ItemName = item.ItemName.Trim();
                existingItem.CategoryID = item.CategoryID;
                existingItem.Category = normalizedVariant.CategoryName;
                existingItem.Size = normalizedVariant.Size;
                existingItem.Color = normalizedVariant.Color;
                existingItem.Layer = normalizedVariant.Layer;
                existingItem.VariantKey = normalizedVariant.VariantKey;
                existingItem.Quantity = item.Quantity;
                existingItem.Unit = item.Unit;
                existingItem.UnitPrice = item.UnitPrice;
                existingItem.IsReorderLevelManuallySet = item.IsReorderLevelManuallySet;

                if (!existingItem.IsReorderLevelManuallySet)
                {
                    existingItem.ReorderLevel = CalculateReorderLevel(existingItem.Quantity);
                }
                else
                {
                    existingItem.ReorderLevel = item.ReorderLevel;
                }

                existingItem.Status = CalculateSTatus(existingItem.Quantity, existingItem.ReorderLevel);

                var afterValues = new
                {
                    existingItem.ItemName,
                    Variant = PaperVariantCatalog.FormatVariantSummary(existingItem),
                    existingItem.Category,
                    existingItem.Size,
                    existingItem.Layer,
                    existingItem.Color,
                    existingItem.VariantKey,
                    existingItem.Quantity,
                    existingItem.Unit,
                    existingItem.UnitPrice,
                    existingItem.ReorderLevel,
                    existingItem.IsReorderLevelManuallySet,
                    existingItem.Status
                };

                var stockSettingsChanged = existingItem.ReorderLevel != previousReorderLevel ||
                                           !string.Equals(existingItem.Status, previousStatus, StringComparison.Ordinal);
                var displayName = PaperVariantCatalog.FormatDisplayName(existingItem);

                if (quantityChanged)
                {
                    RecordStockAudit(
                        existingItem.ItemID,
                        existingItem.ItemID,
                        displayName,
                        currentUserId,
                        "Adjustment",
                        previousQuantity,
                        existingItem.Quantity,
                        "Manual stock adjustment",
                        DateTime.Now,
                        beforeValues,
                        afterValues);
                }
                else if (stockSettingsChanged)
                {
                    RecordStockAudit(
                        existingItem.ItemID,
                        existingItem.ItemID,
                        displayName,
                        currentUserId,
                        "Edit",
                        previousQuantity,
                        existingItem.Quantity,
                        "Inventory edit affecting stock settings",
                        DateTime.Now,
                        beforeValues,
                        afterValues);
                }
                else
                {
                    _context.AuditLogs.Add(AuditLogHelper.CreateEntry(
                        actor: User,
                        action: $"Updated inventory item \"{displayName}\" (ID {existingItem.ItemID}).",
                        entityType: "Inventory",
                        entityId: existingItem.ItemID.ToString(),
                        reason: "Inventory details updated",
                        beforeValues: beforeValues,
                        afterValues: afterValues,
                        timestamp: DateTime.Now,
                        explicitUserId: currentUserId));
                }

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();
                return RedirectToAction(nameof(InventoryItems));
            }
            catch (DbUpdateConcurrencyException)
            {
                await transaction.RollbackAsync();
                ModelState.AddModelError("", "Stock was modified by another transaction. Please reload and try again.");
                PopulateVariantViewBags();
                ViewBag.OriginalQuantity = originalQuantity ?? item.Quantity;
                return View("~/Views/Admin/Inventory/Edit.cshtml", item);
            }
            catch (DbUpdateException)
            {
                await transaction.RollbackAsync();
                if (normalizedVariant != null)
                {
                    var conflictItem = await FindDuplicateVariantAsync(item.CategoryID, normalizedVariant, excludedItemId: item.ItemID);
                    if (conflictItem != null)
                    {
                        ModelState.AddModelError(
                            string.Empty,
                            $"Duplicate paper variant: {normalizedVariant.SuggestedItemName} already exists (Item #{conflictItem.ItemID} - \"{conflictItem.ItemName}\").");
                    }
                    else
                    {
                        ModelState.AddModelError("", "Unable to save changes. Please verify your entries and try again.");
                    }
                }
                else
                {
                    ModelState.AddModelError("", "Unable to save changes. Please verify your entries and try again.");
                }

                PopulateVariantViewBags();
                ViewBag.OriginalQuantity = originalQuantity ?? item.Quantity;
                return View("~/Views/Admin/Inventory/Edit.cshtml", item);
            }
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
            if (!TryGetCurrentUserId(out var currentUserId))
            {
                return Forbid();
            }

            await using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                var item = await _context.Inventory
                    .FromSqlRaw("SELECT * FROM `Inventory` WHERE `ItemID` = {0} FOR UPDATE", id)
                    .AsTracking()
                    .FirstOrDefaultAsync();

                if (item != null)
                {
                    var displayName = PaperVariantCatalog.FormatDisplayName(item);
                    var beforeValues = new
                    {
                        item.ItemName,
                        Variant = PaperVariantCatalog.FormatVariantSummary(item),
                        item.Category,
                        item.Size,
                        item.Layer,
                        item.Color,
                        item.VariantKey,
                        item.Quantity,
                        item.Unit,
                        item.UnitPrice,
                        item.ReorderLevel,
                        item.Status
                    };

                    // Record deletion audit before removing the item (ItemID is null because the item is being deleted;
                    // ItemName preserves the affected variant identity and existing movements retain history via SetNull).
                    RecordStockAudit(
                        null,
                        item.ItemID,
                        displayName,
                        currentUserId,
                        "Delete",
                        item.Quantity,
                        0,
                        "Inventory item deleted",
                        DateTime.Now,
                        beforeValues,
                        new { Deleted = true });

                    _context.Inventory.Remove(item);
                    await _context.SaveChangesAsync();
                    await transaction.CommitAsync();
                    TempData["SuccessMessage"] = $"Item \"{displayName}\" has been deleted successfully.";
                }
                else
                {
                    await transaction.RollbackAsync();
                }
            }
            catch (DbUpdateException)
            {
                await transaction.RollbackAsync();
                TempData["ErrorMessage"] = "Unable to delete this inventory item because it is referenced by other records or was modified concurrently.";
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

        private IQueryable<Inventory> BuildInventoryFilterQuery(string? status, string? category)
        {
            var query = _context.Inventory
                .Include(i => i.CategoryNavigation)
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(status))
            {
                query = query.Where(i => i.Status == status);
            }

            if (!string.IsNullOrWhiteSpace(category))
            {
                var normalizedCategory = PaperVariantCatalog.NormalizeCategoryName(category);
                query = query.Where(i =>
                    i.Category == category ||
                    i.Category == normalizedCategory ||
                    (i.CategoryNavigation != null &&
                     (i.CategoryNavigation.CategoryName == category ||
                      i.CategoryNavigation.CategoryName == normalizedCategory)));
            }

            return query
                .OrderBy(i => i.Category)
                .ThenBy(i => i.Size)
                .ThenBy(i => i.Layer)
                .ThenBy(i => i.Color)
                .ThenBy(i => i.ItemName);
        }

        [HttpGet]
        public async Task<IActionResult> ExportInventoryToExcel(string? status = null, string? category = null)
        {
            var inventoryItems = await BuildInventoryFilterQuery(status, category).ToListAsync();
            using (var workbook = new XLWorkbook())
            {
                var worksheet = workbook.Worksheets.Add("Inventory");
                worksheet.Cell(1, 1).Value = "Item ID";
                worksheet.Cell(1, 2).Value = "Item Name";
                worksheet.Cell(1, 3).Value = "Category";
                worksheet.Cell(1, 4).Value = "Size";
                worksheet.Cell(1, 5).Value = "Layer";
                worksheet.Cell(1, 6).Value = "Color";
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
                    worksheet.Cell(i + 2, 5).Value = item.Layer ?? "N/A";
                    worksheet.Cell(i + 2, 6).Value = item.Color ?? "N/A";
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
        public async Task<IActionResult> ExportInventoryToCsv(string? status = null, string? category = null)
        {
            var inventoryItems = await BuildInventoryFilterQuery(status, category).ToListAsync();
            var csv = new StringBuilder();
            
            csv.AppendLine("Item ID,Item Name,Category,Size,Layer,Color,Quantity,Unit,Unit Price,Reorder Level,Status,Date Added");
            
            foreach (var item in inventoryItems)
            {
                csv.AppendLine($"\"{item.ItemID}\",\"{item.ItemName}\",\"{item.Category ?? ""}\",\"{item.Size ?? "N/A"}\",\"{item.Layer ?? "N/A"}\",\"{item.Color ?? "N/A"}\",\"{item.Quantity}\",\"{item.Unit}\",\"{item.UnitPrice}\",\"{item.ReorderLevel}\",\"{item.Status ?? "N/A"}\",\"{item.DateAdded:yyyy-MM-dd HH:mm:ss}\"");
            }

            var bytes = Encoding.UTF8.GetBytes(csv.ToString());
            return File(bytes, "text/csv", $"Inventory_{DateTime.Now:yyyyMMddHHmmss}.csv");
        }

        [HttpGet]
        public async Task<IActionResult> ExportInventoryToPdf(string? status = null, string? category = null)
        {
            var inventoryItems = await BuildInventoryFilterQuery(status, category).ToListAsync();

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
