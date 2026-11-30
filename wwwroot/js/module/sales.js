// Sales module functionality
const SalesModule = (function () {
    let cartItems = [];
    let allItems = [];
    let servicePrices = {};
    let servicePricesLoaded = false;
    let currentServiceType = null;
    let currentServiceDetails = null;
    let isSubmittingSale = false;
    let pendingIdempotencyKey = null;

    // Initialize sales module
    function initializeSales() {
        loadAllItems();
        loadServicePrices();
        setupEventHandlers();
        setupPaymentMethodHandlers();
        setupServiceHandlers();
    }

    function generateIdempotencyKey() {
        if (window.crypto && typeof window.crypto.randomUUID === 'function') {
            return window.crypto.randomUUID();
        }
        return 'sale-' + Date.now() + '-' + Math.random().toString(36).substring(2, 12);
    }

    function resetPendingSubmissionKey() {
        if (!isSubmittingSale) {
            pendingIdempotencyKey = null;
        }
    }

    function cancelTransactionToListing() {
        cartItems = [];
        pendingIdempotencyKey = null;
        currentServiceType = 'Retail';
        $('#serviceType').val('Retail');
        $('#printingSection').slideUp();
        $('#laminationSection').slideUp();
        $('#searchBox').val('');
        $('#paperItem').val('');
        $('#pageCount').val(1);
        $('#copies').val(1);
        $('#paperNeeded').val('');
        $('#laminationType').val('');
        $('#laminationQuantity').val(1);
        $('input[name="paymentMethod"]').prop('checked', false);
        $('#cashMethod').prop('checked', true);
        $('#creditFields').slideUp();
        $('#clientName').val('');
        $('#dueDate').val('');
        updateTotalAmount();
        togglePaymentMethodSection();
        displayItems(allItems);
    }

    function resetSaleForm() {
        cancelTransactionToListing();
    }

    // Load trusted service prices from server database
    function loadServicePrices() {
        $.ajax({
            url: '/Sales/GetServicePrices',
            type: 'GET',
            dataType: 'json',
            success: function (data) {
                if (data && data.error) {
                    console.error('Error loading service prices:', data.error);
                    return;
                }

                if (!Array.isArray(data)) {
                    console.error('Invalid service prices format received:', data);
                    return;
                }

                const loadedPrices = {};
                data.forEach(item => {
                    const type = item.serviceType ?? item.ServiceType;
                    const option = item.optionKey ?? item.OptionKey;
                    const price = parseFloat(item.unitPrice ?? item.UnitPrice);
                    if (type && option && Number.isFinite(price) && price > 0) {
                        loadedPrices[`${type}:${option}`] = price;
                    }
                });

                servicePrices = loadedPrices;
                servicePricesLoaded = true;
            },
            error: function (xhr, status, error) {
                console.error('AJAX Error loading service prices:', status, error);
            }
        });
    }

    // Setup service type change handlers
    function setupServiceHandlers() {
        $('#serviceType').on('change', function () {
            const serviceType = $(this).val();
            currentServiceType = serviceType;

            // Reset cart when switching services
            if (cartItems.length > 0) {
                const confirm = window.confirm('Switching service type will clear your cart. Continue?');
                if (!confirm) {
                    $(this).val(currentServiceType);
                    return;
                }
                cartItems = [];
                resetPendingSubmissionKey();
            }

            // Show/hide printing section
            if (serviceType === 'Printing' || serviceType === 'Photocopy') {
                $('#printingSection').slideDown();
                $('#laminationSection').slideUp();
                loadPaperItems();
            } else if (serviceType === 'Lamination') {
                $('#laminationSection').slideDown();
                $('#printingSection').slideUp();
            } else {
                $('#printingSection').slideUp();
                $('#laminationSection').slideUp();
            }

            displayItems(serviceType === 'Retail' ? allItems : []);
            displayCartItems();
        });
    }

    // Load paper items from inventory
    function loadPaperItems() {
        $.ajax({
            url: '/Sales/GetPaperItems',
            type: 'GET',
            dataType: 'json',
            success: function (data) {
                if (data && data.error) {
                    console.error('Error loading paper items:', data.error);
                    $('#paperItem').html('<option value="">Error: ' + data.error + '</option>');
                    return;
                }

                if (!Array.isArray(data) || data.length === 0) {
                    $('#paperItem').html('<option value="">No paper items available</option>');
                    return;
                }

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
                if (data && data.error) {
                    console.error('Error loading items:', data.error);
                    showAlert('Error loading items: ' + data.error, 'danger');
                    return;
                }

                if (!Array.isArray(data)) {
                    console.error('Invalid data format received:', data);
                    showAlert('Invalid data format received from server', 'danger');
                    return;
                }

                allItems = data || [];
                currentServiceType = 'Retail';
                displayItems(allItems);
            },
            error: function (xhr, status, error) {
                console.error('AJAX Error loading items:', status, error);
                console.error('Response:', xhr.responseText);
                showAlert('Error loading inventory items: ' + error, 'danger');
            }
        });
    }

    // Setup payment method handlers
    function setupPaymentMethodHandlers() {
        $('input[name="paymentMethod"]').on('change', function () {
            resetPendingSubmissionKey();
            const method = $(this).val();
            if (method === 'Credit') {
                $('#creditFields').slideDown();
            } else {
                $('#creditFields').slideUp();
            }
        });

        $('#clientName, #dueDate').on('change input', function () {
            resetPendingSubmissionKey();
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
                return;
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

        // Add service to cart button
        $(document).on('click', '#addServiceToCart', function () {
            const serviceType = currentServiceType;

            if (!['Printing', 'Photocopy', 'Lamination'].includes(serviceType)) {
                alert('Please select a valid service type');
                return;
            }

            if (!servicePricesLoaded) {
                alert('Service prices are still loading. Please try again in a moment.');
                loadServicePrices();
                return;
            }

            let serviceDetails = {};
            let itemName = `${serviceType}`;
            let quantity = 1;

            if (serviceType === 'Lamination') {
                const laminationType = $('#laminationType').val();
                const laminationSize = $('#laminationSize').val();
                const laminationQuantity = Number($('#laminationQuantity').val());

                if (!laminationType) {
                    alert('Please select lamination type');
                    return;
                }

                if (!Number.isInteger(laminationQuantity) || laminationQuantity < 1 || laminationQuantity > 10000) {
                    alert('Items must be a whole number from 1 to 10,000');
                    return;
                }

                itemName = `${serviceType} - ${laminationType} ${laminationSize} (${laminationQuantity} items)`;
                quantity = laminationQuantity;
                serviceDetails = {
                    LaminationType: laminationType,
                    Size: laminationSize,
                    Items: laminationQuantity
                };
            } else if (serviceType === 'Printing' || serviceType === 'Photocopy') {
                const paperItemValue = $('#paperItem').val();
                const paperItemText = $('#paperItem option:selected').text();
                const paperSize = $('#paperSize').val();
                const printColor = $('#printColor').val();
                const pageCount = Number($('#pageCount').val());
                const copies = Number($('#copies').val());
                const printSide = $('#printSide').val();

                if (!paperItemValue) {
                    alert('Please select a paper type');
                    return;
                }

                if (!Number.isInteger(pageCount) || pageCount < 1 || pageCount > 10000 ||
                    !Number.isInteger(copies) || copies < 1 || copies > 10000) {
                    alert('Pages and copies must be whole numbers from 1 to 10,000');
                    return;
                }

                itemName = `${serviceType} - ${paperItemText} (${pageCount} pages x ${copies} copies)`;
                quantity = 1;
                serviceDetails = {
                    PaperType: paperItemValue,
                    PaperTypeLabel: paperItemText,
                    PaperSize: paperSize,
                    PrintColor: printColor,
                    PageCount: pageCount,
                    Copies: copies,
                    PrintSide: printSide,
                    PaperNeeded: pageCount * copies
                };
            }

            const servicePrice = calculateServicePrice(serviceType, quantity, serviceDetails);
            if (!Number.isFinite(servicePrice) || servicePrice <= 0) {
                alert('Unable to calculate a valid service price');
                return;
            }

            const serviceItem = {
                ItemID: null,
                ItemName: itemName,
                UnitPrice: servicePrice,
                Quantity: 1,
                Total: servicePrice,
                ServiceType: serviceType,
                ServiceDetails: serviceDetails
            };

            cartItems.push(serviceItem);
            resetPendingSubmissionKey();
            displayCartItems();
            updateTotalAmount();
            togglePaymentMethodSection();

            // Reset fields
            if (serviceType === 'Lamination') {
                $('#laminationType').val('');
                $('#laminationQuantity').val(1);
            } else {
                $('#paperItem').val('');
                $('#pageCount').val(1);
                $('#copies').val(1);
                $('#paperNeeded').val('');
            }

            alert('Service added to cart!');
        });

        // Cancel before saving: discard cart and return to original Sales Module item listing
        $(document).on('click', '#cancelTransaction', function () {
            if (isSubmittingSale) {
                return;
            }
            cancelTransactionToListing();
        });

        // Save transaction with service support and duplicate submission protection
        $(document).on('click', '#saveTransaction', function () {
            if (isSubmittingSale) {
                return;
            }

            if (cartItems.length === 0) {
                alert('Please add items to cart');
                return;
            }

            const paymentMethod = $('input[name="paymentMethod"]:checked').val() || 'Cash';
            const grandTotal = Math.round(calculateGrandTotal() * 100) / 100;

            if (!['Cash', 'GCash', 'Credit'].includes(paymentMethod)) {
                alert('Please select a valid payment method');
                return;
            }

            if (!Number.isFinite(grandTotal) || grandTotal <= 0) {
                alert('Transaction total must be greater than zero');
                return;
            }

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

                if (Number.isNaN(selectedDate.getTime()) || selectedDate <= today) {
                    alert('Due date must be in the future');
                    return;
                }
            }

            if (!pendingIdempotencyKey) {
                pendingIdempotencyKey = generateIdempotencyKey();
            }

            const payloadCart = cartItems.map(item => {
                const subTotal = Math.round(item.Quantity * item.UnitPrice * 100) / 100;
                return {
                    ItemID: item.ItemID || null,
                    Quantity: item.Quantity,
                    UnitPrice: item.UnitPrice,
                    SubTotal: subTotal,
                    ServiceType: item.ServiceType || null,
                    ServiceDetails: item.ServiceDetails ? JSON.stringify(item.ServiceDetails) : null
                };
            });

            const token = $('input[name="__RequestVerificationToken"]').val();

            const saleRequest = {
                IdempotencyKey: pendingIdempotencyKey,
                GrandTotal: grandTotal,
                PaymentMethod: paymentMethod,
                CurrentServiceType: currentServiceType,
                CartItems: payloadCart
            };

            if (paymentMethod === 'Credit') {
                saleRequest.ClientName = $('#clientName').val();
                saleRequest.DueDate = $('#dueDate').val();
            }

            const $saveBtn = $('#saveTransaction');
            isSubmittingSale = true;
            $saveBtn.prop('disabled', true);

            $.ajax({
                url: '/Sales/SaveSale',
                type: 'POST',
                contentType: 'application/json; charset=utf-8',
                headers: {
                    'RequestVerificationToken': token,
                    'Idempotency-Key': pendingIdempotencyKey
                },
                data: JSON.stringify(saleRequest),
                dataType: 'json',
                success: function (response) {
                    if (response.success) {
                        alert(response.message);
                        pendingIdempotencyKey = null;
                        resetSaleForm();
                    } else if (response.duplicate) {
                        alert(response.message);
                        if (response.saleId) {
                            pendingIdempotencyKey = null;
                            resetSaleForm();
                        }
                    } else {
                        pendingIdempotencyKey = null;
                        alert('Error: ' + response.message);
                    }
                },
                error: function (xhr, status, error) {
                    const responseJson = xhr.responseJSON;
                    if (xhr.status === 409 && responseJson && responseJson.duplicate) {
                        alert(responseJson.message || 'This transaction has already been processed.');
                        if (responseJson.saleId) {
                            pendingIdempotencyKey = null;
                            resetSaleForm();
                        }
                        return;
                    }

                    console.error('Save Transaction Error:', error);
                    console.error('Response:', xhr.responseText);
                    alert('Error saving transaction: ' + (responseJson?.message || error));
                },
                complete: function () {
                    isSubmittingSale = false;
                    $saveBtn.prop('disabled', false);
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

            resetPendingSubmissionKey();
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
                resetPendingSubmissionKey();
                displayCartItems();
                updateTotalAmount();
            }
        });
    }

    // Calculate service price preview using rates loaded from server database
    function calculateServicePrice(serviceType, quantity, details) {
        let pricePerUnit = 0;

        switch (serviceType) {
            case 'Printing': {
                const printTotalPages = details.PageCount * details.Copies;
                pricePerUnit = servicePrices[`Printing:${details.PrintColor}`] || 0;
                return Math.round(pricePerUnit * printTotalPages * 100) / 100;
            }
            case 'Photocopy': {
                const photocopyTotalPages = details.PageCount * details.Copies;
                pricePerUnit = servicePrices[`Photocopy:${details.PrintColor}`] || 0;
                return Math.round(pricePerUnit * photocopyTotalPages * 100) / 100;
            }
            case 'Lamination': {
                pricePerUnit = servicePrices['Lamination:Default'] || 0;
                return Math.round(pricePerUnit * quantity * 100) / 100;
            }
            default:
                return 0;
        }
    }

    // Display available items
    function displayItems(items) {
        if (!Array.isArray(items)) {
            console.error('displayItems received non-array:', items);
            $('#salesBody').html('<tr><td colspan="5" class="text-center text-danger">Invalid data received</td></tr>');
            return;
        }

        if (items.length === 0) {
            if (currentServiceType === 'Retail') {
                $('#salesBody').html('<tr><td colspan="5" class="text-center">No items found</td></tr>');
            } else {
                $('#salesBody').html('');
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
                    <button type="button" class="btn btn-sm btn-danger removeFromCart"
                            data-id="${item.ItemID || 'service-' + index}"
                            data-index="${index}">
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

    $(document).on('click.salesCart', '.removeFromCart', function (event) {
        event.preventDefault();

        const itemIndex = $(this).closest('tr').index();
        const item = cartItems[itemIndex];

        if (item && item.ItemID == null) {
            cartItems.splice(itemIndex, 1);
        } else {
            const itemId = $(this).data('id');
            cartItems = cartItems.filter(i => i.ItemID !== itemId);
        }

        resetPendingSubmissionKey();
        displayCartItems();
        updateTotalAmount();
        togglePaymentMethodSection();
    });

    // Helper function for alerts
    function showAlert(message, type = 'info') {
        alert(message);
    }

    // Public API
    return {
        init: initializeSales
    };
})();
