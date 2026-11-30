using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PrintTrack.Data;
using PrintTrack.Models;
using PrintTrack.Services;
using System.Collections.Concurrent;
using System.Security.Claims;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;


namespace PrintTrack.Controllers
{
    [Authorize(Roles = "Staff")]
    public class SalesController : Controller
    {
        private const decimal MaxTransactionAmount = 999999.99m;
        private const int MaxServiceUnits = 10000;
        private static readonly ConcurrentDictionary<string, byte> _inFlightSales = new();
        private static readonly HashSet<string> ValidServiceTypes = new(StringComparer.Ordinal)
        {
            "Printing", "Photocopy", "Lamination"
        };
        private static readonly HashSet<string> ValidPaperSizes = new(StringComparer.Ordinal)
        {
            "A4", "A3", "Short", "Long", "Legal"
        };
        private static readonly HashSet<string> ValidPrintColors = new(StringComparer.Ordinal)
        {
            "Black & White", "Colored"
        };
        private static readonly HashSet<string> ValidPrintSides = new(StringComparer.Ordinal)
        {
            "Single Side", "Back-to-Back"
        };
        private static readonly HashSet<string> ValidLaminationTypes = new(StringComparer.Ordinal)
        {
            "Matte", "Glossy", "Satin"
        };

        private readonly ApplicationDBContext _context;

        public SalesController(ApplicationDBContext context)
        {
            _context = context;
        }

        public IActionResult Index()
        {
            var items = _context.Inventory.ToList();
            return View(items);
        }

        public IActionResult Sales()
        {
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult SaveSale([FromBody] SaleRequest request)
        {
            if (request == null)
            {
                return Json(new { success = false, message = "Invalid transaction request." });
            }

            // Get current user ID from claims
            var userIdClaim = User.FindFirst("UserId");
            if (userIdClaim == null || !int.TryParse(userIdClaim.Value, out int userId))
            {
                return Json(new { success = false, message = "User information not found" });
            }

            // Validate idempotency key to prevent duplicate submissions
            var idempotencyKey = !string.IsNullOrWhiteSpace(request.IdempotencyKey)
                ? request.IdempotencyKey.Trim()
                : Request.Headers["Idempotency-Key"].FirstOrDefault()?.Trim();

            if (!IsValidIdempotencyKey(idempotencyKey))
            {
                return Json(new { success = false, message = "Invalid or missing transaction submission key." });
            }

            var inFlightKey = $"{userId}:{idempotencyKey}";
            if (!_inFlightSales.TryAdd(inFlightKey, 0))
            {
                return Conflict(new
                {
                    success = false,
                    duplicate = true,
                    message = "This transaction is already being processed."
                });
            }

            try
            {
                var existingSale = _context.Sales
                    .AsNoTracking()
                    .FirstOrDefault(s => s.ProcessedBy == userId && s.IdempotencyKey == idempotencyKey);

                if (existingSale != null)
                {
                    return Conflict(new
                    {
                        success = false,
                        duplicate = true,
                        message = "This transaction has already been processed.",
                        saleId = existingSale.SaleID
                    });
                }

                var cartItems = request.CartItems ?? new List<SalesDetails>();
                var paymentMethod = request.PaymentMethod;

                if (cartItems.Count == 0)
                {
                    return Json(new { success = false, message = "At least one item or service is required." });
                }

                if (request.GrandTotal <= 0 || cartItems.Any(item =>
                    item.Quantity < 1 ||
                    item.Quantity > MaxServiceUnits ||
                    item.UnitPrice <= 0 ||
                    item.SubTotal <= 0))
                {
                    return Json(new { success = false, message = "Transaction items must have valid quantities and prices." });
                }

                if (paymentMethod != "Cash" && paymentMethod != "GCash" && paymentMethod != "Credit")
                {
                    return Json(new { success = false, message = "Invalid payment method." });
                }

                if (cartItems.Any(item =>
                    (item.ServiceType != null &&
                     (!ValidServiceTypes.Contains(item.ServiceType) || item.ItemID.HasValue)) ||
                    (item.ServiceType == null && !item.ItemID.HasValue)))
                {
                    return Json(new { success = false, message = "Invalid item or service selection." });
                }

                // Validate credit fields upfront
                string? trimmedClientName = null;
                if (paymentMethod == "Credit")
                {
                    if (string.IsNullOrWhiteSpace(request.ClientName))
                    {
                        return Json(new { success = false, message = "Client name is required for credit sales" });
                    }

                    trimmedClientName = request.ClientName.Trim();
                    if (trimmedClientName.Length > 100)
                    {
                        return Json(new { success = false, message = "Client name is too long." });
                    }

                    if (request.DueDate == null || request.DueDate <= DateTime.Now)
                    {
                        return Json(new { success = false, message = "Due date must be in the future" });
                    }
                }

                using var transaction = _context.Database.BeginTransaction();
                try
                {
                    var duplicateInTx = _context.Sales
                        .AsNoTracking()
                        .FirstOrDefault(s => s.ProcessedBy == userId && s.IdempotencyKey == idempotencyKey);

                    if (duplicateInTx != null)
                    {
                        return Conflict(new
                        {
                            success = false,
                            duplicate = true,
                            message = "This transaction has already been processed.",
                            saleId = duplicateInTx.SaleID
                        });
                    }

                    var hasServiceItems = cartItems.Any(item => item.ServiceType != null);
                    var activeServicePrices = hasServiceItems
                        ? _context.ServicePrices.AsNoTracking().Where(sp => sp.IsActive).ToList()
                        : new List<ServicePrice>();

                    List<int> printablePaperCategoryIds = new();
                    if (cartItems.Any(item => item.ServiceType == "Printing" || item.ServiceType == "Photocopy"))
                    {
                        printablePaperCategoryIds = _context.Categories
                            .AsNoTracking()
                            .Where(c =>
                                c.CategoryName == PaperVariantCatalog.BondPaper ||
                                c.CategoryName == PaperVariantCatalog.CopyPaper70Gsm ||
                                c.CategoryName == "Copy Paper" ||
                                c.CategoryName == "Copy Paper - 70 GSM")
                            .Select(c => c.CategoryID)
                            .ToList();
                    }

                    var retailItemIds = cartItems
                        .Where(item => item.ItemID.HasValue)
                        .Select(item => item.ItemID!.Value)
                        .Distinct()
                        .OrderBy(id => id)
                        .ToList();

                    // Lock affected inventory rows in ascending ItemID order inside the transaction
                    // to prevent overselling and avoid deadlocks under concurrent checkouts.
                    var lockedInventory = new Dictionary<int, Inventory>(retailItemIds.Count);
                    foreach (var itemId in retailItemIds)
                    {
                        var lockedItem = _context.Inventory
                            .FromSqlRaw("SELECT * FROM `Inventory` WHERE `ItemID` = {0} FOR UPDATE", itemId)
                            .AsTracking()
                            .FirstOrDefault();

                        if (lockedItem != null)
                        {
                            lockedInventory[itemId] = lockedItem;
                        }
                    }

                    var validatedLines = new List<SalesDetails>(cartItems.Count);
                    var requestedRetailQuantities = new Dictionary<int, int>();

                    foreach (var item in cartItems)
                    {
                        if (item.ItemID.HasValue)
                        {
                            if (!lockedInventory.TryGetValue(item.ItemID.Value, out var inventoryItem))
                            {
                                return Json(new { success = false, message = $"Item with ID {item.ItemID} not found" });
                            }

                            if (inventoryItem.Status != null &&
                                inventoryItem.Status != "Active" &&
                                inventoryItem.Status != "Low Stock")
                            {
                                return Json(new { success = false, message = $"Item {inventoryItem.ItemName} is not available" });
                            }

                            requestedRetailQuantities.TryGetValue(inventoryItem.ItemID, out var cumulativeQty);
                            cumulativeQty += item.Quantity;
                            if (cumulativeQty > inventoryItem.Quantity)
                            {
                                return Json(new { success = false, message = $"Not enough stock for item {inventoryItem.ItemName}" });
                            }
                            requestedRetailQuantities[inventoryItem.ItemID] = cumulativeQty;

                            // Preserve existing retail price validation using trusted database values
                            if (item.UnitPrice != inventoryItem.UnitPrice)
                            {
                                return Json(new { success = false, message = $"Invalid price for item {inventoryItem.ItemName}" });
                            }

                            var trustedUnitPrice = inventoryItem.UnitPrice;
                            var trustedSubTotal = Math.Round(trustedUnitPrice * item.Quantity, 2, MidpointRounding.AwayFromZero);

                            if (trustedSubTotal <= 0 || trustedSubTotal > MaxTransactionAmount)
                            {
                                return Json(new { success = false, message = "Transaction amount exceeds maximum allowed limit." });
                            }

                            if (Math.Round(item.SubTotal, 2, MidpointRounding.AwayFromZero) != trustedSubTotal)
                            {
                                return Json(new { success = false, message = $"Invalid subtotal for item {inventoryItem.ItemName}" });
                            }

                            validatedLines.Add(new SalesDetails
                            {
                                ItemID = inventoryItem.ItemID,
                                Quantity = item.Quantity,
                                UnitPrice = trustedUnitPrice,
                                SubTotal = trustedSubTotal,
                                ServiceType = null,
                                ServiceDetails = null
                            });
                        }
                        else
                        {
                            // Calculate and validate service prices on the server using trusted database values
                            if (!TryValidateAndCalculateServiceLine(
                                    item,
                                    activeServicePrices,
                                    printablePaperCategoryIds,
                                    out var validatedServiceLine,
                                    out var serviceError))
                            {
                                return Json(new { success = false, message = serviceError });
                            }

                            validatedLines.Add(validatedServiceLine!);
                        }
                    }

                    var serverGrandTotal = Math.Round(validatedLines.Sum(line => line.SubTotal), 2, MidpointRounding.AwayFromZero);
                    if (serverGrandTotal <= 0 || serverGrandTotal > MaxTransactionAmount)
                    {
                        return Json(new { success = false, message = "Transaction total is invalid." });
                    }

                    if (Math.Round(request.GrandTotal, 2, MidpointRounding.AwayFromZero) != serverGrandTotal)
                    {
                        return Json(new { success = false, message = "Transaction total is invalid." });
                    }

                    // Create new sale using server-calculated total
                    var sale = new Sales()
                    {
                        TransactionDate = DateTime.Now,
                        TotalAmount = serverGrandTotal,
                        ProcessedBy = userId,
                        PaymentMethod = paymentMethod,
                        PaymentStatus = paymentMethod == "Credit" ? "Unpaid" : "Paid",
                        ApprovalStatus = "Pending",
                        IdempotencyKey = idempotencyKey
                    };

                    if (paymentMethod == "Credit")
                    {
                        sale.ClientName = trimmedClientName;
                        sale.DueDate = request.DueDate;
                    }

                    _context.Sales.Add(sale);
                    _context.SaveChanges();

                    // Save sale details and update inventory
                    var stockChanges = new List<object>();
                    foreach (var line in validatedLines)
                    {
                        line.SaleID = sale.SaleID;
                        _context.SalesDetails.Add(line);

                        // Only update inventory for retail items (when ItemID is not null)
                        if (line.ItemID.HasValue)
                        {
                            var inventoryItem = lockedInventory[line.ItemID.Value];
                            if (inventoryItem.Quantity < line.Quantity)
                            {
                                transaction.Rollback();
                                return Json(new { success = false, message = $"Not enough stock for item {inventoryItem.ItemName}" });
                            }

                            var previousQuantity = inventoryItem.Quantity;
                            inventoryItem.Quantity -= line.Quantity;
                            var newQuantity = inventoryItem.Quantity;
                            inventoryItem.Status ??= "Active";

                            if (inventoryItem.Quantity <= inventoryItem.ReorderLevel)
                            {
                                inventoryItem.Status = "Low Stock";
                            }

                            var displayName = PaperVariantCatalog.FormatDisplayName(inventoryItem);
                            var movementItemName = displayName.Length <= 100 ? displayName : displayName.Substring(0, 100);

                            stockChanges.Add(new
                            {
                                inventoryItem.ItemID,
                                ItemName = displayName,
                                inventoryItem.Category,
                                Variant = PaperVariantCatalog.FormatVariantSummary(inventoryItem),
                                inventoryItem.Size,
                                inventoryItem.Layer,
                                inventoryItem.Color,
                                PreviousQuantity = previousQuantity,
                                NewQuantity = newQuantity
                            });

                            _context.StockMovements.Add(new StockMovement
                            {
                                ItemID = inventoryItem.ItemID,
                                ItemName = movementItemName,
                                UserId = userId,
                                SaleID = sale.SaleID,
                                ChangeType = "Sale",
                                PreviousQuantity = previousQuantity,
                                NewQuantity = newQuantity,
                                QuantityChange = newQuantity - previousQuantity,
                                Reason = $"Stock deducted for Sale #{sale.SaleID}",
                                CreatedAt = sale.TransactionDate
                            });
                        }
                    }

                    _context.SaveChanges();
                    _context.AuditLogs.Add(AuditLogHelper.CreateEntry(
                        actor: User,
                        action: $"Recorded sale #{sale.SaleID} for {serverGrandTotal:N2} ({paymentMethod}).",
                        entityType: "Sale",
                        entityId: sale.SaleID.ToString(),
                        afterValues: new
                        {
                            sale.TotalAmount,
                            sale.PaymentMethod,
                            sale.PaymentStatus,
                            sale.ClientName,
                            ItemCount = validatedLines.Count,
                            RetailStockChanges = stockChanges
                        },
                        timestamp: sale.TransactionDate,
                        explicitUserId: userId));
                    _context.SaveChanges();
                    transaction.Commit();

                    return Json(new { success = true, message = "Transaction saved successfully", saleId = sale.SaleID });
                }
                catch (DbUpdateConcurrencyException)
                {
                    transaction.Rollback();
                    return Conflict(new
                    {
                        success = false,
                        message = "Stock levels changed during checkout. Please review item availability and try again."
                    });
                }
                catch (DbUpdateException ex)
                {
                    transaction.Rollback();

                    var existingAfterConflict = _context.Sales
                        .AsNoTracking()
                        .FirstOrDefault(s => s.ProcessedBy == userId && s.IdempotencyKey == idempotencyKey);

                    if (existingAfterConflict != null)
                    {
                        return Conflict(new
                        {
                            success = false,
                            duplicate = true,
                            message = "This transaction has already been processed.",
                            saleId = existingAfterConflict.SaleID
                        });
                    }

                    var inner = ex.InnerException?.Message ?? ex.Message;
                    return Json(new { success = false, message = $"Error: {inner}" });
                }
                catch (Exception ex)
                {
                    transaction.Rollback();
                    var inner = ex.InnerException?.Message ?? ex.Message;
                    return Json(new { success = false, message = $"Error: {inner}" });
                }
            }
            finally
            {
                _inFlightSales.TryRemove(inFlightKey, out _);
            }
        }

        private bool TryValidateAndCalculateServiceLine(
            SalesDetails submittedItem,
            List<ServicePrice> activeServicePrices,
            List<int> printablePaperCategoryIds,
            out SalesDetails? validatedLine,
            out string errorMessage)
        {
            validatedLine = null;
            errorMessage = string.Empty;

            var serviceType = submittedItem.ServiceType!;
            if (string.IsNullOrWhiteSpace(submittedItem.ServiceDetails))
            {
                errorMessage = "Service details are required.";
                return false;
            }

            JsonDocument serviceDoc;
            try
            {
                serviceDoc = JsonDocument.Parse(submittedItem.ServiceDetails);
            }
            catch (JsonException)
            {
                errorMessage = "Invalid service details.";
                return false;
            }

            using (serviceDoc)
            {
                if (serviceDoc.RootElement.ValueKind != JsonValueKind.Object)
                {
                    errorMessage = "Invalid service details.";
                    return false;
                }

                var root = serviceDoc.RootElement;
                decimal trustedUnitPrice;
                string normalizedDetails;

                if (serviceType == "Printing" || serviceType == "Photocopy")
                {
                    if (printablePaperCategoryIds == null || printablePaperCategoryIds.Count == 0)
                    {
                        errorMessage = "Printable paper category not found.";
                        return false;
                    }

                    if (!TryGetPositiveIntProperty(root, "PaperType", allowString: true, out var paperItemId))
                    {
                        errorMessage = "A valid paper item is required.";
                        return false;
                    }

                    var paperItem = _context.Inventory
                        .AsNoTracking()
                        .FirstOrDefault(i =>
                            i.ItemID == paperItemId &&
                            printablePaperCategoryIds.Contains(i.CategoryID) &&
                            (i.Status == null || i.Status == "Active" || i.Status == "Low Stock"));

                    if (paperItem == null)
                    {
                        errorMessage = "Selected paper item is invalid or unavailable.";
                        return false;
                    }

                    if (!TryGetStringProperty(root, "PaperSize", out var paperSize) || !ValidPaperSizes.Contains(paperSize))
                    {
                        errorMessage = "Invalid paper size selected.";
                        return false;
                    }

                    if (!TryGetStringProperty(root, "PrintColor", out var printColor) || !ValidPrintColors.Contains(printColor))
                    {
                        errorMessage = "Invalid print color selected.";
                        return false;
                    }

                    if (!TryGetStringProperty(root, "PrintSide", out var printSide) || !ValidPrintSides.Contains(printSide))
                    {
                        errorMessage = "Invalid print side selected.";
                        return false;
                    }

                    if (!TryGetPositiveIntProperty(root, "PageCount", allowString: false, out var pageCount) || pageCount > MaxServiceUnits)
                    {
                        errorMessage = $"Page count must be a whole number from 1 to {MaxServiceUnits:N0}.";
                        return false;
                    }

                    if (!TryGetPositiveIntProperty(root, "Copies", allowString: false, out var copies) || copies > MaxServiceUnits)
                    {
                        errorMessage = $"Copies must be a whole number from 1 to {MaxServiceUnits:N0}.";
                        return false;
                    }

                    var priceEntry = activeServicePrices.FirstOrDefault(sp =>
                        string.Equals(sp.ServiceType, serviceType, StringComparison.Ordinal) &&
                        string.Equals(sp.OptionKey, printColor, StringComparison.Ordinal));

                    if (priceEntry == null || priceEntry.UnitPrice <= 0)
                    {
                        errorMessage = $"Pricing configuration for {serviceType} ({printColor}) was not found.";
                        return false;
                    }

                    var totalPages = (long)pageCount * copies;
                    trustedUnitPrice = Math.Round(priceEntry.UnitPrice * totalPages, 2, MidpointRounding.AwayFromZero);

                    normalizedDetails = JsonSerializer.Serialize(new
                    {
                        PaperType = paperItem.ItemID.ToString(),
                        PaperTypeLabel = PaperVariantCatalog.FormatDisplayName(paperItem),
                        PaperSize = paperSize,
                        PrintColor = printColor,
                        PageCount = pageCount,
                        Copies = copies,
                        PrintSide = printSide,
                        PaperNeeded = totalPages
                    });
                }
                else if (serviceType == "Lamination")
                {
                    if (!TryGetStringProperty(root, "LaminationType", out var laminationType) || !ValidLaminationTypes.Contains(laminationType))
                    {
                        errorMessage = "Invalid lamination type selected.";
                        return false;
                    }

                    if (!TryGetStringProperty(root, "Size", out var laminationSize) || !ValidPaperSizes.Contains(laminationSize))
                    {
                        errorMessage = "Invalid lamination size selected.";
                        return false;
                    }

                    if (!TryGetPositiveIntProperty(root, "Items", allowString: false, out var laminationItems) || laminationItems > MaxServiceUnits)
                    {
                        errorMessage = $"Lamination items must be a whole number from 1 to {MaxServiceUnits:N0}.";
                        return false;
                    }

                    var priceEntry = activeServicePrices.FirstOrDefault(sp =>
                        string.Equals(sp.ServiceType, "Lamination", StringComparison.Ordinal) &&
                        string.Equals(sp.OptionKey, "Default", StringComparison.Ordinal));

                    if (priceEntry == null || priceEntry.UnitPrice <= 0)
                    {
                        errorMessage = "Pricing configuration for Lamination was not found.";
                        return false;
                    }

                    trustedUnitPrice = Math.Round(priceEntry.UnitPrice * laminationItems, 2, MidpointRounding.AwayFromZero);

                    normalizedDetails = JsonSerializer.Serialize(new
                    {
                        LaminationType = laminationType,
                        Size = laminationSize,
                        Items = laminationItems
                    });
                }
                else
                {
                    errorMessage = "Invalid item or service selection.";
                    return false;
                }

                if (normalizedDetails.Length > 500)
                {
                    errorMessage = "Service details exceed maximum allowed length.";
                    return false;
                }

                if (trustedUnitPrice <= 0 || trustedUnitPrice > MaxTransactionAmount)
                {
                    errorMessage = "Calculated service price exceeds maximum allowed limit.";
                    return false;
                }

                var trustedSubTotal = Math.Round(trustedUnitPrice * submittedItem.Quantity, 2, MidpointRounding.AwayFromZero);
                if (trustedSubTotal <= 0 || trustedSubTotal > MaxTransactionAmount)
                {
                    errorMessage = "Calculated service subtotal exceeds maximum allowed limit.";
                    return false;
                }

                // Never trust prices submitted by JavaScript or browser requests
                if (Math.Round(submittedItem.UnitPrice, 2, MidpointRounding.AwayFromZero) != trustedUnitPrice)
                {
                    errorMessage = $"Invalid price for service {serviceType}.";
                    return false;
                }

                if (Math.Round(submittedItem.SubTotal, 2, MidpointRounding.AwayFromZero) != trustedSubTotal)
                {
                    errorMessage = $"Invalid subtotal for service {serviceType}.";
                    return false;
                }

                validatedLine = new SalesDetails
                {
                    ItemID = null,
                    Quantity = submittedItem.Quantity,
                    UnitPrice = trustedUnitPrice,
                    SubTotal = trustedSubTotal,
                    ServiceType = serviceType,
                    ServiceDetails = normalizedDetails
                };

                return true;
            }
        }

        private static bool IsValidIdempotencyKey(string? key)
        {
            if (string.IsNullOrWhiteSpace(key) || key.Length > 64)
            {
                return false;
            }

            foreach (var ch in key)
            {
                if (!char.IsLetterOrDigit(ch) && ch != '-' && ch != '_')
                {
                    return false;
                }
            }

            return true;
        }

        private static bool TryGetPropertyIgnoreCase(JsonElement root, string propertyName, out JsonElement value)
        {
            if (root.TryGetProperty(propertyName, out value))
            {
                return true;
            }

            foreach (var prop in root.EnumerateObject())
            {
                if (string.Equals(prop.Name, propertyName, StringComparison.OrdinalIgnoreCase))
                {
                    value = prop.Value;
                    return true;
                }
            }

            value = default;
            return false;
        }

        private static bool TryGetStringProperty(JsonElement root, string propertyName, out string value)
        {
            value = string.Empty;
            if (!TryGetPropertyIgnoreCase(root, propertyName, out var prop) || prop.ValueKind != JsonValueKind.String)
            {
                return false;
            }

            var str = prop.GetString()?.Trim();
            if (string.IsNullOrWhiteSpace(str))
            {
                return false;
            }

            value = str;
            return true;
        }

        private static bool TryGetPositiveIntProperty(JsonElement root, string propertyName, bool allowString, out int value)
        {
            value = 0;
            if (!TryGetPropertyIgnoreCase(root, propertyName, out var prop))
            {
                return false;
            }

            if (prop.ValueKind == JsonValueKind.Number && prop.TryGetInt32(out var intVal))
            {
                value = intVal;
                return value >= 1;
            }

            if (allowString && prop.ValueKind == JsonValueKind.String)
            {
                var raw = prop.GetString()?.Trim();
                if (int.TryParse(raw, out var parsedVal))
                {
                    value = parsedVal;
                    return value >= 1;
                }
            }

            return false;
        }

        [HttpGet]
        public JsonResult GetServicePrices()
        {
            try
            {
                var prices = _context.ServicePrices
                    .AsNoTracking()
                    .Where(sp => sp.IsActive)
                    .Select(sp => new
                    {
                        sp.ServiceType,
                        sp.OptionKey,
                        sp.UnitPrice
                    })
                    .ToList();

                return Json(prices);
            }
            catch (Exception ex)
            {
                return Json(new { error = ex.Message });
            }
        }

        [HttpGet]
        public JsonResult GetAllItems()
        {
            try
            {
                var rawItems = _context.Inventory
                    .AsNoTracking()
                    .Where(i => i.Status == null || i.Status == "Active" || i.Status == "Low Stock")
                    .OrderBy(i => i.Category)
                    .ThenBy(i => i.Size)
                    .ThenBy(i => i.Layer)
                    .ThenBy(i => i.Color)
                    .ThenBy(i => i.ItemName)
                    .ToList();

                var items = rawItems.Select(i => new
                {
                    i.ItemID,
                    ItemName = PaperVariantCatalog.FormatDisplayName(i),
                    i.Category,
                    i.Size,
                    i.Layer,
                    i.Color,
                    Variant = PaperVariantCatalog.FormatVariantSummary(i),
                    i.UnitPrice,
                    i.Quantity
                }).ToList();

                return Json(items);
            }
            catch (Exception ex)
            {
                return Json(new { error = ex.Message });
            }
        }

        [HttpGet]
        public JsonResult SearchItem(string term)
        {
            if (string.IsNullOrWhiteSpace(term))
            {
                return Json(new List<object>());
            }

            try
            {
                var normalized = term.Trim();

                var rawItems = _context.Inventory
                    .AsNoTracking()
                    .Where(i =>
                        (EF.Functions.Like(i.ItemName, $"%{normalized}%")
                         || (i.Category != null && EF.Functions.Like(i.Category, $"%{normalized}%"))
                         || (i.Size != null && EF.Functions.Like(i.Size, $"%{normalized}%"))
                         || (i.Layer != null && EF.Functions.Like(i.Layer, $"%{normalized}%"))
                         || (i.Color != null && EF.Functions.Like(i.Color, $"%{normalized}%")))
                        // treat null as active and include Low Stock as searchable
                        && (i.Status == null || i.Status == "Active" || i.Status == "Low Stock")
                    )
                    .OrderBy(i => i.Category)
                    .ThenBy(i => i.Size)
                    .ThenBy(i => i.Layer)
                    .ThenBy(i => i.Color)
                    .ThenBy(i => i.ItemName)
                    .ToList();

                var items = rawItems.Select(i => new
                {
                    i.ItemID,
                    ItemName = PaperVariantCatalog.FormatDisplayName(i),
                    i.Category,
                    i.Size,
                    i.Layer,
                    i.Color,
                    Variant = PaperVariantCatalog.FormatVariantSummary(i),
                    i.UnitPrice,
                    i.Quantity
                }).ToList();

                return Json(items);
            }
            catch (Exception ex)
            {
                return Json(new { error = ex.Message });
            }
        }

        // NEW: Get paper items for printing
        [HttpGet]
        public JsonResult GetPaperItems()
        {
            try
            {
                var printableCategoryIds = _context.Categories
                    .AsNoTracking()
                    .Where(c =>
                        c.CategoryName == PaperVariantCatalog.BondPaper ||
                        c.CategoryName == PaperVariantCatalog.CopyPaper70Gsm ||
                        c.CategoryName == "Copy Paper" ||
                        c.CategoryName == "Copy Paper - 70 GSM")
                    .Select(c => c.CategoryID)
                    .ToList();

                if (printableCategoryIds.Count == 0)
                {
                    return Json(new { error = "Printable paper category not found" });
                }

                var rawPaperItems = _context.Inventory
                    .AsNoTracking()
                    .Where(i => printableCategoryIds.Contains(i.CategoryID)
                        && (i.Status == null || i.Status == "Active" || i.Status == "Low Stock"))
                    .OrderBy(i => i.Category)
                    .ThenBy(i => i.Size)
                    .ThenBy(i => i.Color)
                    .ThenBy(i => i.ItemName)
                    .ToList();

                var paperItems = rawPaperItems.Select(i => new
                {
                    itemId = i.ItemID,
                    itemName = PaperVariantCatalog.FormatDisplayName(i),
                    unitPrice = i.UnitPrice,
                    quantity = i.Quantity
                }).ToList();

                return Json(paperItems);
            }
            catch (Exception ex)
            {
                return Json(new { error = ex.Message });
            }
        }
    }
}
