// Inventory Form Dynamic Fields Module
const InventoryFormModule = (function () {
    'use strict';

    // Category constants - map category names to their display modes
    const CATEGORY_CONFIGS = {
        'Receipt Paper': {
            visibleFields: ['ItemName', 'Quantity', 'Unit', 'UnitPrice', 'ReorderLevel'],
            hiddenFields: ['Color', 'Layer', 'Size']
        },
        'Bond Paper': {
            visibleFields: ['ItemName', 'Color', 'Size', 'Quantity', 'Unit', 'UnitPrice', 'ReorderLevel'],
            hiddenFields: ['Layer']
        },
        'Carbonless Paper': {
            visibleFields: ['ItemName', 'Color', 'Quantity', 'Size', 'Layer', 'Unit', 'UnitPrice', 'ReorderLevel'],
            hiddenFields: []
        },

        'Copy Paper': {
            visibleFields: ['ItemName', 'Color', 'Quantity', 'Size', 'Unit', 'UnitPrice', 'ReorderLevel'],
            hiddenFields: ['Layer']
        },
        'Newsprint': {
            visibleFields: ['ItemName', 'Color', 'Quantity', 'Size', 'Unit', 'UnitPrice', 'ReorderLevel'],
            hiddenFields: ['Layer']
        },

        'default': {
            visibleFields: ['ItemName', 'Color', 'Size', 'Quantity', 'Unit', 'UnitPrice', 'ReorderLevel'],
            hiddenFields: ['Layer']
        }
    };

    // Field ID mappings
    const fieldSelectors = {
        'ItemName': '#ItemName',
        'Color': '[data-field="Color"]',
        'Layer': '#layerDiv',
        'Size': '[data-field="Size"]',
        'Quantity': '[data-field="Quantity"]',
        'Unit': '[data-field="Unit"]',
        'UnitPrice': '[data-field="UnitPrice"]',
        'ReorderLevel': '[data-field="ReorderLevel"]'
    };

    /**
     * Initialize the inventory form module
     */
    function init() {
        setupEventHandlers();
        // Set initial visibility based on selected category
        const categorySelect = document.getElementById('CategoryID');
        if (categorySelect && categorySelect.value) {
            updateFormFields(categorySelect.value);
        }
    }

    /**
     * Setup event handlers
     */
    function setupEventHandlers() {
        const categorySelect = document.getElementById('CategoryID');
        if (categorySelect) {
            categorySelect.addEventListener('change', function () {
                updateFormFields(this.value);
            });
        }
    }

    /**
     * Update form field visibility based on selected category
     */
    function updateFormFields(categoryId) {
        if (!categoryId) {
            showAllFields();
            return;
        }

        // Get the selected category name
        const categorySelect = document.getElementById('CategoryID');
        const selectedOption = categorySelect.options[categorySelect.selectedIndex];
        const categoryName = selectedOption.text;

        // Get configuration for this category
        const config = CATEGORY_CONFIGS[categoryName] || CATEGORY_CONFIGS['default'];

        // Hide all fields first
        hideAllFields();

        // Show only the visible fields for this category
        config.visibleFields.forEach(fieldName => {
            showField(fieldName);
        });

        // Add visual feedback
        updateCategoryIndicator(categoryName);
    }

    /**
     * Show a specific field
     */
    function showField(fieldName) {
        const selector = fieldSelectors[fieldName];
        if (!selector) {
            console.warn(`Field selector not found for: ${fieldName}`);
            return;
        }

        const fieldElements = document.querySelectorAll(selector);
        fieldElements.forEach(element => {
            if (fieldName === 'ItemName') {
                element.closest('.mb-3').style.display = 'block';
            } else {
                element.closest('.mb-3').style.display = 'block';
            }
        });
    }

    /**
     * Hide a specific field
     */
    function hideField(fieldName) {
        const selector = fieldSelectors[fieldName];
        if (!selector) return;

        const fieldElements = document.querySelectorAll(selector);
        fieldElements.forEach(element => {
            const container = element.closest('.mb-3');
            if (container) {
                container.style.display = 'none';
            }
        });
    }

    /**
     * Hide all optional fields
     */
    function hideAllFields() {
        Object.keys(fieldSelectors).forEach(fieldName => {
            if (fieldName !== 'CategoryID') {
                hideField(fieldName);
            }
        });
    }

    /**
     * Show all fields (reset to default)
     */
    function showAllFields() {
        Object.keys(fieldSelectors).forEach(fieldName => {
            showField(fieldName);
        });
    }

    /**
     * Update visual indicator for selected category
     */
    function updateCategoryIndicator(categoryName) {
        const indicator = document.getElementById('categoryIndicator');
        if (indicator) {
            indicator.textContent = categoryName;
            indicator.style.display = 'inline-block';
        }
    }

    // Public API
    return {
        init: init,
        updateFormFields: updateFormFields
    };
})();

// Initialize when DOM is ready
document.addEventListener('DOMContentLoaded', function () {
    InventoryFormModule.init();
});