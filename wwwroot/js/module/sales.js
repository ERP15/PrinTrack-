// Sales module functionality
const SalesModule = (function () {
    let cartItems = [];
    let allItems = [];
    let paperItemsById = {};
    let laminationItemsById = {};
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
        setupPrintingPriceEditor();
        setupLaminationPriceEditor();
        updatePaperSheetDisplay();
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
        $('#retailSection').slideDown();
        $('#searchBox').val('');
        $('#paperItem').val('');
        $('#paperTypeInfo').val('');
        $('#paperColor').val('');
        $('#pageCount').val(1);
        $('#copies').val(1);
        updatePaperSheetDisplay();
        $('#laminationItem').val('');
        $('#laminationSize').val('');
        $('#laminationPriceDisplay').val('₱0.00');
        $('#laminationQuantity').val(1);
        $('input[name="paymentMethod"]').prop('checked', false);
        $('#cashMethod').prop('checked', true);
        $('#creditFields').slideUp();
        $('#clientName').val('');
        $('#dueDate').val('');
        updateTotalAmount();
        togglePaymentMethodSection();
        displayItems(allItems);
        displayCartItems();
    }

    function resetSaleForm() {
        cancelTransactionToListing();
    }

    function calculatePaperSheets(pageCount, copies, printSide) {
        const sheetsPerCopy = printSide === 'Back-to-Back' ? Math.ceil(pageCount / 2) : pageCount;
        return sheetsPerCopy * copies;
    }

    function updatePaperSheetDisplay() {
        const pageCount = Number($('#pageCount').val()) || 0;
        const copies = Number($('#copies').val()) || 0;
        const sheets = pageCount > 0 && copies > 0
            ? calculatePaperSheets(pageCount, copies, $('#printSide').val())
            : 0;
        $('#paperNeeded').val(`${sheets} sheet${sheets === 1 ? '' : 's'}`);
    }

    // Load trusted service prices from server database
    function loadServicePrices() {
        servicePricesLoaded = false;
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
                if (currentServiceType === 'Printing' || currentServiceType === 'Photocopy') {
                    updatePrintColorLabels(currentServiceType);
                }
            },
            error: function (xhr, status, error) {
                console.error('AJAX Error loading service prices:', status, error);
            }
        });
    }

    function selectOrAddOption($select, value) {
        const trimmed = (value || '').trim();
        if (!trimmed || !$select || $select.length === 0) {
            return;
        }
        let matchedValue = null;
        $select.find('option').each(function () {
            if (($(this).val() || '').trim().toLowerCase() === trimmed.toLowerCase()) {
                matchedValue = $(this).val();
                return false;
            }
        });
        if (matchedValue === null) {
            $select.append($('<option></option>').val(trimmed).text(trimmed));
            matchedValue = trimmed;
        }
        $select.val(matchedValue);
    }

    function updateLaminationPriceDisplay(unitPrice) {
        const numericPrice = parseFloat(unitPrice);
        if (Number.isFinite(numericPrice) && numericPrice > 0) {
            $('#laminationPriceDisplay').val(`₱${numericPrice.toFixed(2)}`);
        } else {
            $('#laminationPriceDisplay').val('₱0.00');
        }
    }

    // Setup service type change handlers
    function setupServiceHandlers() {
        $('#pageCount, #copies, #printSide').on('input change', updatePaperSheetDisplay);

        $('#paperItem').on('change', function () {
            const selectedId = String($(this).val() || '');
            const item = paperItemsById[selectedId];
            if (!item) {
                $('#paperTypeInfo').val('');
                $('#paperColor').val('');
                return;
            }
            if (item.size) {
                selectOrAddOption($('#paperSize'), item.size);
            }
            $('#paperTypeInfo').val(item.paperType || '');
            $('#paperColor').val(currentServiceType === 'Photocopy' ? '' : (item.color || ''));
        });

        $('#laminationItem').on('change', function () {
            const selectedId = String($(this).val() || '');
            const item = laminationItemsById[selectedId];
            if (!item) {
                $('#laminationSize').val('');
                updateLaminationPriceDisplay(0);
                return;
            }
            const $matchingSizeOpt = $('#laminationSize option').filter(function () {
                return String($(this).attr('data-item-id') || '') === selectedId;
            }).first();
            if ($matchingSizeOpt.length > 0) {
                $('#laminationSize').val($matchingSizeOpt.val());
            } else if (item.size) {
                selectOrAddOption($('#laminationSize'), item.size);
            }
            updateLaminationPriceDisplay(item.unitPrice);
        });

        $('#laminationSize').on('change', function () {
            const $selectedOpt = $(this).find('option:selected');
            const itemId = String($selectedOpt.attr('data-item-id') || '');
            const optPrice = parseFloat($selectedOpt.attr('data-price'));
            if (itemId && laminationItemsById[itemId]) {
                $('#laminationItem').val(itemId);
                updateLaminationPriceDisplay(laminationItemsById[itemId].unitPrice);
            } else if (Number.isFinite(optPrice) && optPrice > 0) {
                updateLaminationPriceDisplay(optPrice);
            } else {
                updateLaminationPriceDisplay(0);
            }
        });

        $('#serviceType').on('change', function () {
            const serviceType = $(this).val();
            currentServiceType = serviceType;

            // Show/hide service sections without clearing existing cart items
            if (serviceType === 'Printing' || serviceType === 'Photocopy') {
                $('#printingSectionTitle').text(serviceType === 'Photocopy' ? 'Photocopy Details' : 'Printing Details');
                $('#paperColorCol').toggle(serviceType === 'Printing');
                if (serviceType === 'Photocopy') {
                    $('#paperColor').val('');
                }
                $('#retailSection').slideUp();
                $('#printingSection').slideDown();
                $('#laminationSection').slideUp();
                updatePrintColorLabels(serviceType);
                loadPaperItems(serviceType);
            } else if (serviceType === 'Lamination') {
                $('#retailSection').slideUp();
                $('#laminationSection').slideDown();
                $('#printingSection').slideUp();
                loadLaminationItems();
            } else {
                $('#printingSection').slideUp();
                $('#laminationSection').slideUp();
                $('#retailSection').slideDown();
                displayItems(allItems);
            }

            displayCartItems();
        });
    }

    function setupPrintingPriceEditor() {
        $('#editPrintingPrices').on('click', function () {
            if (!servicePricesLoaded) {
                alert('Service prices are still loading. Please try again in a moment.');
                loadServicePrices();
                return;
            }

            const $rows = $('#printingPriceRows').empty();
            ['Printing', 'Photocopy'].forEach(serviceType => {
                $('#printColor option').each(function () {
                    const optionKey = $(this).val();
                    const price = servicePrices[`${serviceType}:${optionKey}`];
                    if (!Number.isFinite(price)) {
                        return;
                    }

                    const $row = $('<tr>');
                    $('<td>').text(serviceType).appendTo($row);
                    $('<td>').text($(this).text().replace(/\s+\(₱[\d,.]+\s*\/ page\)$/, '')).appendTo($row);
                    $('<td>').append(
                        $('<input>', {
                            type: 'number',
                            class: 'form-control printing-service-price',
                            min: '0.01',
                            max: '999999.99',
                            step: '0.01',
                            required: true,
                            value: price.toFixed(2)
                        }).attr('data-service-type', serviceType).attr('data-option-key', optionKey)
                    ).appendTo($row);
                    $rows.append($row);
                });
            });

            $('#printingPriceError').addClass('d-none').text('');
            bootstrap.Modal.getOrCreateInstance(document.getElementById('editPrintingPricesModal')).show();
        });

        $('#savePrintingPrices').on('click', function () {
            const updates = $('#printingPriceRows .printing-service-price').map(function () {
                return {
                    ServiceType: $(this).attr('data-service-type'),
                    OptionKey: $(this).attr('data-option-key'),
                    UnitPrice: Number($(this).val())
                };
            }).get();

            if (updates.length === 0 || updates.some(update =>
                !Number.isFinite(update.UnitPrice) || update.UnitPrice < 0.01 || update.UnitPrice > 999999.99)) {
                $('#printingPriceError').removeClass('d-none').text('Enter a valid price of at least ₱0.01 for each option.');
                return;
            }

            const token = $('input[name="__RequestVerificationToken"]').val();
            const $saveButton = $(this).prop('disabled', true);
            $.ajax({
                url: '/Sales/UpdatePrintingPrices',
                type: 'POST',
                contentType: 'application/json; charset=utf-8',
                headers: { 'RequestVerificationToken': token },
                data: JSON.stringify(updates),
                dataType: 'json',
                success: function (response) {
                    if (!response.success) {
                        $('#printingPriceError').removeClass('d-none').text(response.message || 'Unable to update prices.');
                        return;
                    }

                    updates.forEach(update => {
                        servicePrices[`${update.ServiceType}:${update.OptionKey}`] = update.UnitPrice;
                    });
                    if (currentServiceType === 'Printing' || currentServiceType === 'Photocopy') {
                        updatePrintColorLabels(currentServiceType);
                    }
                    refreshPrintingCartPrices();
                    bootstrap.Modal.getInstance(document.getElementById('editPrintingPricesModal')).hide();
                    loadServicePrices();
                    alert(response.message);
                },
                error: function (xhr) {
                    const message = xhr.responseJSON?.message || 'Unable to update prices.';
                    $('#printingPriceError').removeClass('d-none').text(message);
                },
                complete: function () {
                    $saveButton.prop('disabled', false);
                }
            });
        });
    }

    function refreshPrintingCartPrices() {
        let changed = false;
        cartItems.forEach(item => {
            if (item.ServiceType !== 'Printing' && item.ServiceType !== 'Photocopy') {
                return;
            }

            const updatedPrice = calculateServicePrice(item.ServiceType, 1, item.ServiceDetails);
            if (Number.isFinite(updatedPrice) && updatedPrice > 0) {
                item.UnitPrice = updatedPrice;
                item.Total = updatedPrice;
                changed = true;
            }
        });

        if (changed) {
            resetPendingSubmissionKey();
            displayCartItems();
            updateTotalAmount();
        }
    }

    function setupLaminationPriceEditor() {
        $('#editLaminationPrice').on('click', function () {
            const items = Object.values(laminationItemsById);
            if (items.length === 0) {
                alert('No lamination items available to edit.');
                loadLaminationItems();
                return;
            }

            const $rows = $('#laminationPriceRows').empty();
            items.forEach(item => {
                const $row = $('<tr>');
                $('<td>').text(item.itemName || '').appendTo($row);
                $('<td>').text(item.size || '-').appendTo($row);
                $('<td>').append(
                    $('<input>', {
                        type: 'number',
                        class: 'form-control lamination-item-price',
                        min: '0.01',
                        max: '999999.99',
                        step: '0.01',
                        required: true,
                        value: (Number.isFinite(item.unitPrice) ? item.unitPrice : 0).toFixed(2)
                    }).attr('data-item-id', item.itemId)
                ).appendTo($row);
                $rows.append($row);
            });

            $('#laminationPriceError').addClass('d-none').text('');
            bootstrap.Modal.getOrCreateInstance(document.getElementById('editLaminationPriceModal')).show();
        });

        $('#saveLaminationPrice').on('click', function () {
            const updates = $('#laminationPriceRows .lamination-item-price').map(function () {
                return {
                    ItemID: parseInt($(this).attr('data-item-id'), 10),
                    UnitPrice: Number($(this).val())
                };
            }).get();

            if (updates.length === 0 || updates.some(update =>
                !Number.isInteger(update.ItemID) || update.ItemID <= 0 ||
                !Number.isFinite(update.UnitPrice) || update.UnitPrice < 0.01 || update.UnitPrice > 999999.99)) {
                $('#laminationPriceError').removeClass('d-none').text('Enter a valid price of at least ₱0.01 for each option.');
                return;
            }

            const token = $('input[name="__RequestVerificationToken"]').val();
            const $saveButton = $(this).prop('disabled', true);
            const previouslySelectedItemId = String($('#laminationItem').val() || '');

            $.ajax({
                url: '/Sales/UpdateLaminationPrice',
                type: 'POST',
                contentType: 'application/json; charset=utf-8',
                headers: { 'RequestVerificationToken': token },
                data: JSON.stringify(updates),
                dataType: 'json',
                success: function (response) {
                    if (!response.success) {
                        $('#laminationPriceError').removeClass('d-none').text(response.message || 'Unable to update prices.');
                        return;
                    }

                    const updatedPriceById = {};
                    updates.forEach(update => {
                        const key = String(update.ItemID);
                        updatedPriceById[key] = update.UnitPrice;
                        if (laminationItemsById[key]) {
                            laminationItemsById[key].unitPrice = update.UnitPrice;
                        }
                    });

                    // Reflect updated prices in any Lamination lines currently in the cart
                    let changed = false;
                    cartItems.forEach(item => {
                        if (item.ServiceType === 'Lamination' && item.ServiceDetails) {
                            const idKey = String(item.ServiceDetails.LaminationItemId || '');
                            if (idKey && Number.isFinite(updatedPriceById[idKey])) {
                                item.UnitPrice = updatedPriceById[idKey];
                                item.ServiceDetails.UnitPrice = updatedPriceById[idKey];
                                item.Total = Math.round(item.UnitPrice * item.Quantity * 100) / 100;
                                changed = true;
                            }
                        }
                    });
                    if (changed) {
                        resetPendingSubmissionKey();
                        displayCartItems();
                        updateTotalAmount();
                    }

                    bootstrap.Modal.getInstance(document.getElementById('editLaminationPriceModal')).hide();

                    // Refresh Lamination Details dropdowns & Price field while preserving current selection
                    loadLaminationItems(previouslySelectedItemId);
                    alert(response.message);
                },
                error: function (xhr) {
                    const message = xhr.responseJSON?.message || 'Unable to update prices.';
                    $('#laminationPriceError').removeClass('d-none').text(message);
                },
                complete: function () {
                    $saveButton.prop('disabled', false);
                }
            });
        });
    }

    // Update Color / Coverage dropdown labels with role-specific Printing vs Photocopy rates
    function updatePrintColorLabels(serviceType) {
        const tierLabels = {
            'Black & White': 'Black & White',
            'Colored - Low': 'Colored – Low / Partial (Text or Small Logo, ≤25%)',
            'Colored - Medium': 'Colored – Medium / Half Page (~50%)',
            'Colored - Full': 'Colored – Full / Heavy Graphic (75%–100%)'
        };

        $('#printColor option').each(function () {
            const key = $(this).val();
            const baseLabel = tierLabels[key] || key;
            const rate = servicePrices[`${serviceType}:${key}`];
            if (Number.isFinite(rate) && rate > 0) {
                $(this).text(`${baseLabel} (₱${rate.toFixed(2)} / page)`);
            } else {
                $(this).text(baseLabel);
            }
        });
    }

    // Load paper items strictly matching Printing or Photocopy inventory category
    function loadPaperItems(serviceType) {
        const targetService = serviceType || currentServiceType || 'Printing';
        paperItemsById = {};
        $('#paperTypeInfo').val('');
        $('#paperColor').val('');

        $.ajax({
            url: '/Sales/GetPaperItems',
            type: 'GET',
            data: { serviceType: targetService },
            dataType: 'json',
            success: function (data) {
                if (data && data.error) {
                    console.error('Error loading paper items:', data.error);
                    $('#paperItem').html('<option value="">Error: ' + data.error + '</option>');
                    return;
                }

                if (!Array.isArray(data) || data.length === 0) {
                    $('#paperItem').html('<option value="">No items available for ' + targetService + '</option>');
                    return;
                }

                data.forEach(item => {
                    const id = String(item.itemId ?? item.ItemID ?? item.id ?? '');
                    if (id) {
                        paperItemsById[id] = {
                            itemId: id,
                            itemName: item.itemName ?? item.ItemName ?? item.name ?? '',
                            paperType: item.paperType ?? item.PaperType ?? '',
                            size: item.size ?? item.Size ?? '',
                            color: item.color ?? item.Color ?? '',
                            layer: item.layer ?? item.Layer ?? ''
                        };
                    }
                });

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

    // Load inventory items strictly matching the Lamination category (dynamic sizes & prices from Admin)
    function loadLaminationItems(preferredItemId) {
        laminationItemsById = {};
        updateLaminationPriceDisplay(0);

        $.ajax({
            url: '/Sales/GetLaminationItems',
            type: 'GET',
            cache: false,
            dataType: 'json',
            success: function (data) {
                if (data && data.error) {
                    console.error('Error loading lamination items:', data.error);
                    $('#laminationItem').html('<option value="">Error: ' + data.error + '</option>');
                    $('#laminationSize').html('<option value="">Select Size</option>');
                    return;
                }

                if (!Array.isArray(data) || data.length === 0) {
                    $('#laminationItem').html('<option value="">No lamination items available</option>');
                    $('#laminationSize').html('<option value="">No sizes configured</option>');
                    return;
                }

                data.forEach(item => {
                    const id = String(item.itemId ?? item.ItemID ?? item.id ?? '');
                    const price = parseFloat(item.unitPrice ?? item.UnitPrice ?? 0) || 0;
                    if (id) {
                        laminationItemsById[id] = {
                            itemId: id,
                            itemName: item.itemName ?? item.ItemName ?? item.name ?? '',
                            size: (item.size ?? item.Size ?? '').trim(),
                            color: item.color ?? item.Color ?? '',
                            unitPrice: price
                        };
                    }
                });

                const itemOptions = '<option value="">Select Lamination Item</option>' +
                    data.map(item => {
                        const id = item.itemId ?? item.ItemID ?? item.id ?? '';
                        const name = item.itemName ?? item.ItemName ?? item.name ?? '';
                        const price = parseFloat(item.unitPrice ?? item.UnitPrice ?? 0) || 0;
                        const priceTag = price > 0 ? ` (₱${price.toFixed(2)})` : '';
                        return `<option value="${id}">${name}${priceTag}</option>`;
                    }).join('');
                $('#laminationItem').html(itemOptions);

                const sizeOptions = '<option value="">Select Size</option>' +
                    data.filter(item => (item.size ?? item.Size ?? '').trim().length > 0)
                        .map(item => {
                            const id = item.itemId ?? item.ItemID ?? item.id ?? '';
                            const size = (item.size ?? item.Size ?? '').trim();
                            const price = parseFloat(item.unitPrice ?? item.UnitPrice ?? 0) || 0;
                            const label = price > 0 ? `${size} — ₱${price.toFixed(2)}` : size;
                            return `<option value="${size}" data-item-id="${id}" data-price="${price.toFixed(2)}">${label}</option>`;
                        }).join('');
                $('#laminationSize').html(sizeOptions);

                if (preferredItemId && laminationItemsById[String(preferredItemId)]) {
                    $('#laminationItem').val(String(preferredItemId)).trigger('change');
                }
            },
            error: function (xhr, status, error) {
                console.error('AJAX Error loading lamination items:', error);
                $('#laminationItem').html('<option value="">Error loading lamination items</option>');
                $('#laminationSize').html('<option value="">Error loading sizes</option>');
            }
        });
    }

    // Load all Retail Products inventory items from the server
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
                displayCartItems();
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
        $(document).on('click', '.addServiceToCartBtn, #addServiceToCart', function () {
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
                const $selectedSizeOpt = $('#laminationSize option:selected');
                const laminationItemId = $('#laminationItem').val() || String($selectedSizeOpt.attr('data-item-id') || '');
                const selectedItem = laminationItemsById[String(laminationItemId)];
                const laminationItemText = selectedItem ? selectedItem.itemName : $('#laminationItem option:selected').text();
                const laminationSize = $('#laminationSize').val();
                const laminationQuantity = Number($('#laminationQuantity').val());
                const laminationUnitPrice = selectedItem && Number.isFinite(selectedItem.unitPrice) && selectedItem.unitPrice > 0
                    ? selectedItem.unitPrice
                    : parseFloat($selectedSizeOpt.attr('data-price'));

                if (!laminationItemId) {
                    alert('Please select a lamination item');
                    return;
                }

                if (!laminationSize) {
                    alert('Please select a lamination size');
                    return;
                }

                if (!Number.isInteger(laminationQuantity) || laminationQuantity < 1 || laminationQuantity > 10000) {
                    alert('Items must be a whole number from 1 to 10,000');
                    return;
                }

                itemName = `${serviceType} - ${laminationItemText} [${laminationSize}] (${laminationQuantity} items)`;
                quantity = laminationQuantity;
                serviceDetails = {
                    LaminationItemId: laminationItemId,
                    LaminationItemLabel: laminationItemText,
                    Size: laminationSize,
                    Items: laminationQuantity,
                    UnitPrice: Number.isFinite(laminationUnitPrice) && laminationUnitPrice > 0 ? laminationUnitPrice : null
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

                const paperSheets = calculatePaperSheets(pageCount, copies, printSide);
                itemName = `${serviceType} - ${paperItemText} [${printColor}] (${pageCount} pages x ${copies} copies; ${paperSheets} sheets)`;
                quantity = paperSheets;
                serviceDetails = {
                    PaperType: paperItemValue,
                    PaperTypeLabel: paperItemText,
                    PaperSize: paperSize,
                    PrintColor: printColor,
                    PageCount: pageCount,
                    Copies: copies,
                    PrintSide: printSide,
                    PaperNeeded: paperSheets
                };
            }

            const unitPrice = calculateServicePrice(serviceType, 1, serviceDetails);
            if (!Number.isFinite(unitPrice) || unitPrice <= 0) {
                alert('Unable to calculate a valid service price');
                return;
            }

            const itemTotal = Math.round(unitPrice * (serviceType === 'Printing' || serviceType === 'Photocopy' ? 1 : quantity) * 100) / 100;
            const serviceItem = {
                ItemID: null,
                ItemName: itemName,
                UnitPrice: unitPrice,
                Quantity: quantity,
                Total: itemTotal,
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
                $('#laminationItem').val('');
                $('#laminationSize').val('');
                $('#laminationPriceDisplay').val('₱0.00');
                $('#laminationQuantity').val(1);
            } else {
                $('#paperItem').val('');
                $('#pageCount').val(1);
                $('#copies').val(1);
                updatePaperSheetDisplay();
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
                const isPrintingService = item.ServiceType === 'Printing' || item.ServiceType === 'Photocopy';
                const subTotal = isPrintingService
                    ? Math.round(item.Total * 100) / 100
                    : Math.round(item.Quantity * item.UnitPrice * 100) / 100;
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

        // Update quantity for both retail items and services (Printing, Photocopy, Lamination)
        $(document).on('input change', '.itemQuantity', function (event) {
            const index = parseInt($(this).attr('data-index'), 10);
            const item = Number.isInteger(index) ? cartItems[index] : null;
            if (!item) {
                return;
            }

            if (item.ServiceType === 'Printing' || item.ServiceType === 'Photocopy') {
                $(this).val(item.Quantity);
                return;
            }

            const rawVal = $(this).val();
            const newQuantity = Number(rawVal);

            if (!Number.isInteger(newQuantity) || newQuantity < 1 || newQuantity > 10000) {
                if (event.type === 'change') {
                    $(this).val(item.Quantity);
                }
                return;
            }

            item.Quantity = newQuantity;
            item.Total = Math.round(item.UnitPrice * item.Quantity * 100) / 100;

            const $row = $(this).closest('tr');
            if (item.ServiceType === 'Lamination' && item.ServiceDetails) {
                item.ServiceDetails.Items = newQuantity;
                const label = item.ServiceDetails.LaminationItemLabel || item.ServiceDetails.Size || 'Lamination';
                item.ItemName = `${item.ServiceType} - ${label} [${item.ServiceDetails.Size}] (${newQuantity} items)`;
                $row.find('.cart-item-name').text(item.ItemName);
            }

            $row.find('.cart-item-total').text(`₱${item.Total.toFixed(2)}`);
            resetPendingSubmissionKey();
            updateTotalAmount();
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
                const configuredPrice = details && Number.isFinite(parseFloat(details.UnitPrice)) && parseFloat(details.UnitPrice) > 0
                    ? parseFloat(details.UnitPrice)
                    : (servicePrices['Lamination:Default'] || 0);
                pricePerUnit = configuredPrice;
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
            $('#retailItemsBody').html('<tr><td colspan="4" class="text-center text-danger">Invalid data received</td></tr>');
            return;
        }

        if (items.length === 0) {
            if (currentServiceType === 'Retail') {
                $('#retailItemsBody').html('<tr><td colspan="4" class="text-center">No items found</td></tr>');
            } else {
                $('#retailItemsBody').html('');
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
                    <td>
                        <button type="button" class="btn btn-sm btn-primary addToCart" 
                                data-id="${id}" 
                                data-name="${name}" 
                                data-price="${unitPrice}">
                            Add to Cart
                        </button>
                    </td>
                </tr>
            `;
        }).join('');

        $('#retailItemsBody').html(html);
    }

    // Display items in cart
    function displayCartItems() {
        if (cartItems.length === 0) {
            $('#cartTotalFooter').hide();
            $('#salesBody').html('<tr><td colspan="5" class="text-center">No items in cart</td></tr>');
            return;
        }

        const html = cartItems.map((item, index) => `
            <tr>
                <td class="cart-item-name">${item.ItemName}</td>
                <td>₱${parseFloat(item.UnitPrice).toFixed(2)}</td>
                <td>
                    <input type="number" class="form-control itemQuantity" 
                           style="width: 80px;" 
                           value="${item.Quantity}" 
                           min="1"
                           max="${item.ServiceType === 'Printing' || item.ServiceType === 'Photocopy' ? '100000000' : '10000'}"
                           ${item.ServiceType === 'Printing' || item.ServiceType === 'Photocopy' ? 'readonly' : ''}
                           data-index="${index}"
                           data-id="${item.ItemID || 'service-' + index}">
                </td>
                <td class="cart-item-total">₱${parseFloat(item.Total).toFixed(2)}</td>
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
        $('#cartTotalFooter').show();
    }

    // Update total amount display
    function updateTotalAmount() {
        const total = cartItems.reduce((sum, item) => sum + (item.Total || 0), 0);
        $('#totalAmount').text(total.toFixed(2));
        if (cartItems.length > 0) {
            $('#cartTotalFooter').show();
        } else {
            $('#cartTotalFooter').hide();
        }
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
