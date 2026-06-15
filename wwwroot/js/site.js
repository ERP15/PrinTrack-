//controls for the sidebar toggle button.
const toggler = document.querySelector(".btn");
const sidebar = document.querySelector("#sidebar");
const main = document.querySelector(".main");

toggler.addEventListener("click", function () {
    sidebar.classList.toggle("collapsed");
    main.classList.toggle("expanded");
});

//Sales module functionality
let cartItems = [];
let allItems = [];

// Initialize sales module
function initializeSales() {
    loadAllItems();
    setupEventHandlers();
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

    // Save transaction
    $(document).on('click', '#saveTransaction', function () {
        if (cartItems.length === 0) {
            alert('Please add items to cart');
            return;
        }

        const grandTotal = calculateGrandTotal();

        // prepare cart payload
        const payloadCart = cartItems.map(i => ({
            ItemID: i.ItemID,
            Quantity: i.Quantity,
            UnitPrice: i.UnitPrice,
            SubTotal: i.Quantity * i.UnitPrice
        }));

        // Get CSRF token from the page
        const token = $('input[name="__RequestVerificationToken"]').val();

        
        $.ajax({
            url: '/Sales/SaveSale',
            type: 'POST',
            contentType: 'application/json; charset=utf-8',
            headers: {
                'RequestVerificationToken': token
            },
            data: JSON.stringify({ GrandTotal: grandTotal, CartItems: payloadCart }),
            dataType: 'json',
            success: function (response) {
                if (response.success) {
                    alert(response.message);
                    cartItems = [];
                    displayItems(allItems);
                    updateTotalAmount();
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
    });

    // Remove from cart
    $(document).on('click', '.removeFromCart', function () {
        const itemId = $(this).data('id');
        cartItems = cartItems.filter(i => i.ItemID !== itemId);
        displayCartItems();
        updateTotalAmount();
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