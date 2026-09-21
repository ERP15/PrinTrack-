//controls for the sidebar toggle button.
const toggler = document.querySelector(".sidebar-toggle");
const sidebar = document.querySelector("#sidebar");
const main = document.querySelector(".main");

if (toggler && sidebar && main) {
    toggler.addEventListener("click", function () {
        sidebar.classList.toggle("expanded");
        main.classList.toggle("expanded");
    });
}

// Sales module functionality
let cartItems = [];
let allItems = [];
let currentServiceType = null; // NEW: Track current service type
let currentServiceDetails = null; // NEW: Track service details

// Initialize sales module
function initializeSales() {
    loadAllItems();
    setupEventHandlers();
    setupPaymentMethodHandlers();
    setupServiceHandlers(); // NEW: Setup service type handlers
}

// NEW: Setup service type change handlers
function setupServiceHandlers() {
    $('#serviceType').on('change', function () {
        const serviceType = $(this).val();
        currentServiceType = serviceType;

        // Reset cart when switching services
        if (cartItems.length > 0) {
            const confirm = window.confirm('Switching service type will clear your cart. Continue?');
            if (!confirm) {
                $(this).val(currentServiceType); // Revert selection
                return;
            }
            cartItems = [];
        }

        // Show/hide printing section
        if (serviceType === 'Printing' || serviceType === 'Photocopy') {
            $('#printingSection').slideDown();
            // Load paper items for printing
            loadPaperItems();
        } else {
            $('#printingSection').slideUp();
        }

        displayItems(serviceType === 'Retail' ? allItems : []);
        displayCartItems();
    });
}

// NEW: Load paper items from inventory - MODIFIED to use camelCase
function loadPaperItems() {
    $.ajax({
        url: '/Sales/GetPaperItems',
        type: 'GET',
        dataType: 'json',
        success: function (data) {
            console.log('Paper items response:', data);
            
            if (data && data.error) {
                console.error('Error loading paper items:', data.error);
                $('#paperItem').html('<option value="">Error: ' + data.error + '</option>');
                return;
            }

            if (!Array.isArray(data) || data.length === 0) {
                $('#paperItem').html('<option value="">No paper items available</option>');
                return;
            }

            // Handle both camelCase and PascalCase responses
            const options = '<option value="">Select Paper</option>' +
                data.map(item => {
                    const id = item.itemId ?? item.ItemID ?? item.id ?? '';
                    const name = item.itemName ?? item.ItemName ?? item.name ?? '';
                    
                    return `<option value="${id}">${name}</option>`;
                }).join('');

            $('#paperItem').html(options);
        },
        error: function (xhr, status, error) {
            console.error('AJAX Error loading paper items:', error);
            $('#paperItem').html('<option value="">Error loading papers</option>');
        }
    });
}

// Load all inventory items from the server
function loadAllItems() {
    $.ajax({
        url: '/Sales/GetAllItems',
        type: 'GET',
        dataType: 'json',
        success: function (data) {
            console.log('Sales.GetAllItems response:', data);
            if (data && data.error) {
                console.error('Error loading items:', data.error);
                return;
            }
            allItems = data || [];
            currentServiceType = 'Retail'; // Default to retail
            displayItems(allItems);
        },
        error: function (xhr, status, error) {
            console.error('AJAX Error:', error);
            alert('Error loading inventory items');
        }
    });
}

// Setup payment method handlers
function setupPaymentMethodHandlers() {
    $('input[name="paymentMethod"]').on('change', function () {
        const method = $(this).val();
        if (method === 'Credit') {
            $('#creditFields').slideDown();
        } else {
            $('#creditFields').slideUp();
        }
    });
}

// Toggle payment method section visibility
function togglePaymentMethodSection() {
    if (cartItems.length > 0) {
        $('#paymentMethodSection').slideDown();
    } else {
        $('#paymentMethodSection').slideUp();
    }
}

// Setup all event handlers
function setupEventHandlers() {
    // Search functionality
    $('#searchBox').on('keyup', function () {
        if (currentServiceType !== 'Retail') {
            return; // Search only for retail
        }

        const searchTerm = $(this).val();

        if (searchTerm.length === 0) {
            displayItems(allItems);
            return;
        }

        $.ajax({
            url: '/Sales/SearchItem',
            type: 'GET',
            data: { term: searchTerm },
            dataType: 'json',
            success: function (data) {
                if (data.error) {
                    console.error('Search error:', data.error);
                    return;
                }
                displayItems(data);
            }
        });
    });

    // NEW: Add service to cart button
    $(document).on('click', '#addServiceToCart', function () {
        // Validate service details
        const serviceType = currentServiceType;
        const paperItemValue = $('#paperItem').val();
        const paperItemText = $('#paperItem option:selected').text();
        const paperSize = $('#paperSize').val();
        const printColor = $('#printColor').val();
        const pageCount = parseInt($('#pageCount').val()) || 1;
        const copies = parseInt($('#copies').val()) || 1;
        const printSide = $('#printSide').val();

        if ((serviceType === 'Printing' || serviceType === 'Photocopy') && !paperItemValue) {
            alert('Please select a paper type');
            return;
        }

        // Create service item
        const servicePrice = calculateServicePrice(serviceType, pageCount, copies, printColor);

        const serviceItem = {
            ItemID: null, // Services don't have item IDs
            ItemName: `${serviceType} - ${paperItemText} (${pageCount} pages x ${copies} copies)`,
            UnitPrice: servicePrice,
            Quantity: 1,
            Total: servicePrice,
            ServiceType: serviceType,
            ServiceDetails: {
                PaperType: paperItemValue || null,
                PaperTypeLabel: paperItemText,
                PaperSize: paperSize,
                PrintColor: printColor,
                PageCount: pageCount,
                Copies: copies,
                PrintSide: printSide,
                PaperNeeded: pageCount * copies
            }
        };

        cartItems.push(serviceItem);
        displayCartItems();
        updateTotalAmount();
        togglePaymentMethodSection();

        // Reset form
        $('#paperItem').val('');
        $('#pageCount').val(1);
        $('#copies').val(1);
        $('#paperNeeded').val('');
        
        alert('Service added to cart!');
    });

    // MODIFIED: Save transaction with service support
    $(document).on('click', '#saveTransaction', function () {
        if (cartItems.length === 0) {
            alert('Please add items to cart');
            return;
        }

        const paymentMethod = $('input[name="paymentMethod"]:checked').val() || 'Cash';
        const grandTotal = calculateGrandTotal();

        // Validate payment method specific fields
        if (paymentMethod === 'Credit') {
            const clientName = $('#clientName').val().trim();
            const dueDate = $('#dueDate').val();

            if (!clientName) {
                alert('Please enter client name for credit sales');
                return;
            }

            if (!dueDate) {
                alert('Please select a due date for credit sales');
                return;
            }

            const selectedDate = new Date(dueDate);
            const today = new Date();
            today.setHours(0, 0, 0, 0);

            if (selectedDate <= today) {
                alert('Due date must be in the future');
                return;
            }
        }

        // MODIFIED: Prepare cart payload - handle both retail and service items
        const payloadCart = cartItems.map(item => ({
            ItemID: item.ItemID || null, // null for services, ItemID for retail
            Quantity: item.Quantity,
            UnitPrice: item.UnitPrice,
            SubTotal: item.Quantity * item.UnitPrice,
            ServiceType: item.ServiceType || null,
            ServiceDetails: item.ServiceDetails ? JSON.stringify(item.ServiceDetails) : null
        }));

        const token = $('input[name="__RequestVerificationToken"]').val();

        const saleRequest = {
            GrandTotal: grandTotal,
            PaymentMethod: paymentMethod,
            CurrentServiceType: currentServiceType,
            CartItems: payloadCart
        };

        if (paymentMethod === 'Credit') {
            saleRequest.ClientName = $('#clientName').val();
            saleRequest.DueDate = $('#dueDate').val();
        }

        $.ajax({
            url: '/Sales/SaveSale',
            type: 'POST',
            contentType: 'application/json; charset=utf-8',
            headers: {
                'RequestVerificationToken': token
            },
            data: JSON.stringify(saleRequest),
            dataType: 'json',
            success: function (response) {
                if (response.success) {
                    alert(response.message);
                    cartItems = [];
                    currentServiceType = 'Retail';
                    displayItems(allItems);
                    updateTotalAmount();
                    $('#serviceType').val('Retail').change();
                    $('input[name="paymentMethod"]').prop('checked', false);
                    $('#cashMethod').prop('checked', true);
                    $('#creditFields').slideUp();
                    $('#clientName').val('');
                    $('#dueDate').val('');
                } else {
                    alert('Error: ' + response.message);
                }
            },
            error: function (xhr, status, error) {
                console.error('Save Transaction Error:', error);
                console.error('Response:', xhr.responseText);
                alert('Error saving transaction: ' + error);
            }
        });
    });

    // Add to cart button for retail items
    $(document).on('click', '.addToCart', function () {
        if (currentServiceType !== 'Retail') {
            alert('Switch to Retail service type to add products');
            return;
        }

        const itemId = $(this).data('id');
        const itemName = $(this).data('name');
        const unitPrice = parseFloat($(this).data('price'));

        const existingItem = cartItems.find(i => i.ItemID === itemId && !i.ServiceType);

        if (existingItem) {
            existingItem.Quantity++;
            existingItem.Total = existingItem.Quantity * unitPrice;
        } else {
            cartItems.push({
                ItemID: itemId,
                ItemName: itemName,
                UnitPrice: unitPrice,
                Quantity: 1,
                Total: unitPrice,
                ServiceType: null
            });
        }

        displayCartItems();
        updateTotalAmount();
        togglePaymentMethodSection();
    });

    // Remove from cart
    $(document).on('click', '.removeFromCart', function () {
        const itemId = $(this).data('id');
        cartItems = cartItems.filter(i => i.ItemID !== itemId);
        displayCartItems();
        updateTotalAmount();
        togglePaymentMethodSection();
    });

    // Update quantity
    $(document).on('change', '.itemQuantity', function () {
        const itemId = $(this).data('id');
        const newQuantity = parseInt($(this).val());
        const item = cartItems.find(i => i.ItemID === itemId);

        if (item && newQuantity > 0) {
            item.Quantity = newQuantity;
            item.Total = item.Quantity * item.UnitPrice;
            displayCartItems();
            updateTotalAmount();
        }
    });
}

// NEW: Calculate service price based on type and specifications
function calculateServicePrice(serviceType, pageCount, copies, printColor) {
    const totalPages = pageCount * copies;
    let pricePerPage = 0;

    switch (serviceType) {
        case 'Printing':
            pricePerPage = printColor === 'Colored' ? 2.50 : 1.50;
            break;
        case 'Photocopy':
            pricePerPage = printColor === 'Colored' ? 2.00 : 0.50;
            break;
        case 'Lamination':
            pricePerPage = 5.00; // Per sheet
            break;
        default:
            pricePerPage = 0;
    }

    return pricePerPage * totalPages;
}

// Display available items
function displayItems(items) {
    if (!Array.isArray(items) || items.length === 0) {
        if (currentServiceType === 'Retail') {
            $('#salesBody').html('<tr><td colspan="5" class="text-center">No items found</td></tr>');
        }
        return;
    }

    const html = items.map(item => {
        const id = item.ItemID ?? item.itemId ?? item.itemID ?? item.id ?? '';
        const name = item.ItemName ?? item.itemName ?? item.name ?? '';
        const unitPrice = parseFloat(item.UnitPrice ?? item.unitPrice ?? item.price ?? 0) || 0;
        const qty = item.Quantity ?? item.quantity ?? item.qty ?? 0;

        return `
            <tr>
                <td>${name}</td>
                <td>₱${unitPrice.toFixed(2)}</td>
                <td>${qty}</td>
                <td>-</td>
                <td>
                    <button class="btn btn-sm btn-primary addToCart" 
                            data-id="${id}" 
                            data-name="${name}" 
                            data-price="${unitPrice}">
                        Add to Cart
                    </button>
                </td>
            </tr>
        `;
    }).join('');
    $('#salesBody').html(html);
}

// Display items in cart
function displayCartItems() {
    if (cartItems.length === 0) {
        $('#salesBody').html('<tr><td colspan="5" class="text-center">No items in cart</td></tr>');
        return;
    }

    const html = cartItems.map((item, index) => `
        <tr>
            <td>${item.ItemName}</td>
            <td>₱${parseFloat(item.UnitPrice).toFixed(2)}</td>
            <td>
                <input type="number" class="form-control itemQuantity" 
                       style="width: 70px;" 
                       value="${item.Quantity}" 
                       min="1" 
                       data-id="${item.ItemID || 'service-' + index}">
            </td>
            <td>₱${parseFloat(item.Total).toFixed(2)}</td>
            <td>
                <button class="btn btn-sm btn-danger removeFromCart" data-id="${item.ItemID || 'service-' + index}">
                    Remove
                </button>
            </td>
        </tr>
    `).join('');

    $('#salesBody').html(html);
}

// Update total amount display
function updateTotalAmount() {
    const total = cartItems.reduce((sum, item) => sum + (item.Total || 0), 0);
    $('#totalAmount').text(total.toFixed(2));
}

// Calculate grand total
function calculateGrandTotal() {
    return cartItems.reduce((sum, item) => sum + (item.Total || 0), 0);
}

//filters data table and exports to pdf
const exportPdfBtn = document.getElementById("exportPdfBtn");
if (exportPdfBtn) {
    exportPdfBtn.addEventListener("click", function () {

        // get values from date inputs
        const startInput = document.getElementById("startDate");
        const endInput = document.getElementById("endDate");

        const startDate = startInput ? startInput.value : '';
        const endDate = endInput ? endInput.value : '';

        let url = "/Admin/SalesReportPDF?";
        if (startDate) {
            url += `startDate=${startDate}&`;
        }

        if (endDate) {
            url += `endDate=${endDate}`;
        }
        window.location.href = url;
    });
}

// Staff side: filters data table and exports to pdf
const staffExportPdfBtn = document.getElementById("staffExportPdfBtn");
if (staffExportPdfBtn) {
    staffExportPdfBtn.addEventListener("click", function () {
        // get values from date inputs
        const startInput = document.getElementById("startDate");
        const endInput = document.getElementById("endDate");

        const startDate = startInput ? startInput.value : '';
        const endDate = endInput ? endInput.value : '';

        let url = "/Staff/StaffSalesReportPDF?";
        if (startDate) {
            url += `startDate=${startDate}&`;
        }

        if (endDate) {
            url += `endDate=${endDate}`;
        }
        window.location.href = url;
    });
}


// Credit Collections - Update Payment Status
$(document).ready(function () {
    $('.updateStatus').on('click', function (e) {
        e.preventDefault();

        const saleId = $(this).data('sale-id');
        const newStatus = $(this).data('status');
        const $button = $(this);

        if (!saleId || !newStatus) {
            alert('Invalid sale ID or status');
            return;
        }

        // Show confirmation dialog
        if (!confirm(`Are you sure you want to mark this sale as ${newStatus}?`)) {
            return;
        }

        // Disable button to prevent double-click
        $button.prop('disabled', true).html('<i class="fa-solid fa-spinner fa-spin"></i> Updating...');

        // Send AJAX request
        $.ajax({
            url: '/Admin/UpdateCreditCollectionStatus',
            type: 'POST',
            dataType: 'json',
            data: {
                saleId: saleId,
                status: newStatus
            },
            headers: {
                'X-CSRF-TOKEN': $('input[name="__RequestVerificationToken"]').val()
            },
            success: function (response) {
                if (response.success) {
                    // Show success message
                    alert(response.message);

                    // Reload the page to reflect changes
                    location.reload();
                } else {
                    alert('Error: ' + response.message);
                    $button.prop('disabled', false).html('<i class="fa-solid fa-' + (newStatus === 'Partial' ? 'hourglass-half' : 'check') + '"></i> ' + newStatus);
                }
            },
            error: function (xhr, status, error) {
                console.error('AJAX Error:', error);
                alert('An error occurred while updating the status.');
                $button.prop('disabled', false).html('<i class="fa-solid fa-' + (newStatus === 'Partial' ? 'hourglass-half' : 'check') + '"></i> ' + newStatus);
            }
        });
    });
});
