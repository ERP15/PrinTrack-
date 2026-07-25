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

//Sales module functionality
let cartItems = [];
let allItems = [];

// Initialize sales module
function initializeSales() {
    loadAllItems();
    setupEventHandlers();
    setupPaymentMethodHandlers(); // NEW: Setup payment method toggle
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
            displayItems(allItems);
        },
        error: function (xhr, status, error) {
            console.error('AJAX Error:', error);
            console.error('Response:', xhr.responseText);
            alert('Error loading inventory items');
        }
    });
}

// NEW: Setup payment method handlers
function setupPaymentMethodHandlers() {
    // Toggle credit fields visibility based on payment method
    $('input[name="paymentMethod"]').on('change', function () {
        const method = $(this).val();
        if (method === 'Credit') {
            $('#creditFields').slideDown();
        } else {
            $('#creditFields').slideUp();
        }
    });
}

// NEW: Toggle payment method section visibility
function togglePaymentMethodSection() {
    if (cartItems.length > 0) {
        $('#paymentMethodSection').slideDown();
    } else {
        $('#paymentMethodSection').slideUp();
    }
}

// Setup all event handlers for the sales module
function setupEventHandlers() {
    // Search functionality
    $('#searchBox').on('keyup', function () {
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
            },
            error: function (xhr, status, error) {
                console.error('Search AJAX Error:', error);
            }
        });
    });

    // MODIFIED: Save transaction with payment method support
    $(document).on('click', '#saveTransaction', function () {
        if (cartItems.length === 0) {
            alert('Please add items to cart');
            return;
        }

        // Get payment method
        const paymentMethod = $('input[name="paymentMethod"]:checked').val() || 'Cash';
        const grandTotal = calculateGrandTotal();
        // Validate payment method specific fields
        if (paymentMethod === 'Credit') {
            const clientName = $('#clientName').val().trim();  // CHANGED: customerName → clientName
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

        // Prepare cart payload
        const payloadCart = cartItems.map(i => ({
            ItemID: i.ItemID,
            Quantity: i.Quantity,
            UnitPrice: i.UnitPrice,
            SubTotal: i.Quantity * i.UnitPrice
        }));

        // Get CSRF token from the page
        const token = $('input[name="__RequestVerificationToken"]').val();

        // MODIFIED: Include payment method and credit fields in payload
        const saleRequest = {
            GrandTotal: grandTotal,
            PaymentMethod: paymentMethod,
            CartItems: payloadCart
        };

        // Add credit fields if payment method is Credit
        if (paymentMethod === 'Credit') {
            saleRequest.ClientName = $('#clientName').val();  // CHANGED: CustomerName → ClientName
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
                    displayItems(allItems);
                    updateTotalAmount();
                    // Reset form
                    $('input[name="paymentMethod"]').prop('checked', false);
                    $('#cashMethod').prop('checked', true);
                    $('#creditFields').slideUp();
                    $('#clientName').val('');  // Changed from customerName to clientName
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

    // Add to cart button
    $(document).on('click', '.addToCart', function () {
        const itemId = $(this).data('id');
        const itemName = $(this).data('name');
        const unitPrice = parseFloat($(this).data('price'));

        const existingItem = cartItems.find(i => i.ItemID === itemId);

        if (existingItem) {
            existingItem.Quantity++;
            existingItem.Total = existingItem.Quantity * unitPrice;
        } else {
            cartItems.push({
                ItemID: itemId,
                ItemName: itemName,
                UnitPrice: unitPrice,
                Quantity: 1,
                Total: unitPrice
            });
        }

        displayCartItems();
        updateTotalAmount();
        togglePaymentMethodSection(); // NEW: Toggle payment method section
    });

    // Remove from cart
    $(document).on('click', '.removeFromCart', function () {
        const itemId = $(this).data('id');
        cartItems = cartItems.filter(i => i.ItemID !== itemId);
        displayCartItems();
        updateTotalAmount();
        togglePaymentMethodSection(); // NEW: Toggle payment method section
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

// Display available items (defensive field access for different JSON casings)
function displayItems(items) {
    if (!Array.isArray(items) || items.length === 0) {
        $('#salesBody').html('<tr><td colspan="5" class="text-center">No items found</td></tr>');
        return;
    }

    const html = items.map(item => {
        // handle PascalCase or camelCase JSON properties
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
    const html = cartItems.map(item => `
        <tr>
            <td>${item.ItemName}</td>
            <td>₱${parseFloat(item.UnitPrice).toFixed(2)}</td>
            <td>
                <input type="number" class="form-control itemQuantity" 
                       style="width: 70px;" 
                       value="${item.Quantity}" 
                       min="1" 
                       data-id="${item.ItemID}">
            </td>
            <td>₱${parseFloat(item.Total).toFixed(2)}</td>
            <td>
                <button class="btn btn-sm btn-danger removeFromCart" data-id="${item.ItemID}">
                    Remove
                </button>
            </td>
        </tr>
    `).join('');

    $('#salesBody').html(html || '<tr><td colspan="5" class="text-center">No items in cart</td></tr>');
}

// Update total amount display
function updateTotalAmount() {
    const total = cartItems.reduce((sum, item) => sum + item.Total, 0);
    $('#totalAmount').text(total.toFixed(2));
}

// Calculate grand total
function calculateGrandTotal() {
    return cartItems.reduce((sum, item) => sum + item.Total, 0);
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
