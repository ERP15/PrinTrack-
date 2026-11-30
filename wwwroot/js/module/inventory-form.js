// Inventory Form Dynamic Paper Variant Hierarchy Module
// Hierarchy: Category -> Size -> Layer -> Color (showing only relevant fields per paper type)
const InventoryFormModule = (function () {
    'use strict';

    const FALLBACK_CATALOG = {
        'Bond Paper': {
            categoryName: 'Bond Paper',
            sizes: ['Short', 'Long'],
            layers: [],
            colors: ['White', 'Yellow', 'Blue', 'Green', 'Pink'],
            layerColors: {},
            requiresSize: true,
            requiresLayer: false,
            requiresColor: true
        },
        'Carbonless Paper': {
            categoryName: 'Carbonless Paper',
            sizes: ['Short', 'Long'],
            layers: ['Top', 'Middle', 'Bottom'],
            colors: [],
            layerColors: {
                'Top': ['White'],
                'Middle': ['Yellow', 'Blue', 'Green', 'Pink'],
                'Bottom': ['Yellow', 'Blue', 'Green', 'Pink']
            },
            requiresSize: true,
            requiresLayer: true,
            requiresColor: true
        },
        'Copy Paper \u2013 70 GSM': {
            categoryName: 'Copy Paper \u2013 70 GSM',
            sizes: ['Short', 'A4', 'Long'],
            layers: [],
            colors: [],
            layerColors: {},
            requiresSize: true,
            requiresLayer: false,
            requiresColor: false
        },
        'Newsprint': {
            categoryName: 'Newsprint',
            sizes: ['Short', 'Long'],
            layers: [],
            colors: [],
            layerColors: {},
            requiresSize: true,
            requiresLayer: false,
            requiresColor: false
        }
    };

    let catalog = FALLBACK_CATALOG;
    let formElement = null;
    let categorySelect = null;
    let fixedCategoryInput = null;
    let sizeContainer = null;
    let sizeSelect = null;
    let layerContainer = null;
    let layerSelect = null;
    let colorContainer = null;
    let colorSelect = null;
    let itemNameInput = null;
    let isAutoNameEnabled = false;
    let userEditedItemName = false;
    let initialValuesApplied = false;

    function normalizeCategoryName(name) {
        const trimmed = (name || '').trim();
        if (!trimmed) return '';
        const lower = trimmed.toLowerCase();
        if (lower === 'copy paper' || lower === 'copy paper - 70 gsm' || lower === 'copy paper \u2013 70 gsm') {
            return 'Copy Paper \u2013 70 GSM';
        }
        return trimmed;
    }

    function getCatalogRule(categoryName) {
        const normalized = normalizeCategoryName(categoryName);
        if (!normalized) return null;
        return catalog[normalized] || catalog[categoryName] || null;
    }

    function getSelectedCategoryName() {
        if (categorySelect && categorySelect.tagName === 'SELECT') {
            if (!categorySelect.value) return '';
            const option = categorySelect.options[categorySelect.selectedIndex];
            return option ? option.text.trim() : '';
        }

        if (fixedCategoryInput) {
            return (fixedCategoryInput.dataset.categoryName || fixedCategoryInput.value || '').trim();
        }

        return '';
    }

    function setContainerVisible(container, selectEl, visible, required) {
        if (!container) return;
        container.style.display = visible ? 'block' : 'none';
        if (selectEl) {
            selectEl.disabled = !visible;
            selectEl.required = Boolean(visible && required);
            if (!visible) {
                selectEl.value = '';
            }
        }
    }

    function populateSelect(selectEl, placeholder, options, selectedValue) {
        if (!selectEl) return;
        selectEl.innerHTML = '';

        const defaultOpt = document.createElement('option');
        defaultOpt.value = '';
        defaultOpt.textContent = placeholder;
        selectEl.appendChild(defaultOpt);

        (options || []).forEach(function (val) {
            const opt = document.createElement('option');
            opt.value = val;
            opt.textContent = val;
            if (selectedValue && selectedValue.toLowerCase() === String(val).toLowerCase()) {
                opt.selected = true;
            }
            selectEl.appendChild(opt);
        });
    }

    function getAllowedColors(rule, selectedLayer) {
        if (!rule) return [];
        if (rule.layerColors && Object.keys(rule.layerColors).length > 0) {
            if (!selectedLayer) return [];
            const key = Object.keys(rule.layerColors).find(
                k => k.toLowerCase() === selectedLayer.toLowerCase()
            );
            return key ? rule.layerColors[key] : [];
        }
        return rule.colors || [];
    }

    function updateSuggestedItemName() {
        if (!isAutoNameEnabled || userEditedItemName || !itemNameInput) {
            return;
        }

        const categoryName = normalizeCategoryName(getSelectedCategoryName());
        if (!categoryName) {
            return;
        }

        const parts = [categoryName];
        if (sizeSelect && !sizeSelect.disabled && sizeSelect.value) {
            parts.push(sizeSelect.value);
        }
        if (layerSelect && !layerSelect.disabled && layerSelect.value) {
            parts.push(layerSelect.value);
        }
        if (colorSelect && !colorSelect.disabled && colorSelect.value) {
            parts.push(colorSelect.value);
        }

        itemNameInput.value = parts.join(' - ');
    }

    function updateColorOptions(rule, preferredColor) {
        if (!rule || !rule.requiresColor) {
            setContainerVisible(colorContainer, colorSelect, false, false);
            return;
        }

        if (rule.requiresLayer) {
            const selectedLayer = layerSelect ? layerSelect.value : '';
            const allowedColors = getAllowedColors(rule, selectedLayer);

            if (!selectedLayer) {
                populateSelect(colorSelect, '-- Select Layer First --', [], '');
                setContainerVisible(colorContainer, colorSelect, true, true);
                if (colorSelect) {
                    colorSelect.disabled = true;
                }
                return;
            }

            let targetColor = preferredColor || (colorSelect ? colorSelect.value : '');
            if (allowedColors.length === 1 && !targetColor) {
                targetColor = allowedColors[0];
            }
            populateSelect(colorSelect, '-- Select Color --', allowedColors, targetColor);
            setContainerVisible(colorContainer, colorSelect, true, true);
            if (allowedColors.length === 1 && colorSelect) {
                colorSelect.value = allowedColors[0];
            }
        } else {
            const targetColor = preferredColor || (colorSelect ? colorSelect.value : '');
            populateSelect(colorSelect, '-- Select Color --', rule.colors || [], targetColor);
            setContainerVisible(colorContainer, colorSelect, true, true);
        }
    }

    function updateFieldsForCategory(useInitialValues) {
        const categoryName = getSelectedCategoryName();
        const rule = getCatalogRule(categoryName);

        const preferredSize = useInitialValues && sizeSelect ? (sizeSelect.dataset.initialValue || sizeSelect.value) : (sizeSelect ? sizeSelect.value : '');
        const preferredLayer = useInitialValues && layerSelect ? (layerSelect.dataset.initialValue || layerSelect.value) : (layerSelect ? layerSelect.value : '');
        const preferredColor = useInitialValues && colorSelect ? (colorSelect.dataset.initialValue || colorSelect.value) : (colorSelect ? colorSelect.value : '');

        if (!categoryName) {
            setContainerVisible(sizeContainer, sizeSelect, false, false);
            setContainerVisible(layerContainer, layerSelect, false, false);
            setContainerVisible(colorContainer, colorSelect, false, false);
            return;
        }

        if (!rule) {
            // Non-paper/custom category fallback
            setContainerVisible(sizeContainer, sizeSelect, false, false);
            setContainerVisible(layerContainer, layerSelect, false, false);
            setContainerVisible(colorContainer, colorSelect, false, false);
            return;
        }

        // 1. Size
        if (rule.requiresSize) {
            populateSelect(sizeSelect, '-- Select Size --', rule.sizes, preferredSize);
            setContainerVisible(sizeContainer, sizeSelect, true, true);
        } else {
            setContainerVisible(sizeContainer, sizeSelect, false, false);
        }

        // 2. Layer (Carbonless Paper only)
        if (rule.requiresLayer) {
            populateSelect(layerSelect, '-- Select Layer --', rule.layers, preferredLayer);
            setContainerVisible(layerContainer, layerSelect, true, true);
        } else {
            setContainerVisible(layerContainer, layerSelect, false, false);
        }

        // 3. Color (Bond Paper directly; Carbonless Paper filtered by Layer)
        updateColorOptions(rule, preferredColor);
        updateSuggestedItemName();
    }

    function init() {
        if (window.paperVariantCatalog && typeof window.paperVariantCatalog === 'object') {
            catalog = Object.assign({}, FALLBACK_CATALOG, window.paperVariantCatalog);
        }

        formElement = document.getElementById('inventoryForm') || document.querySelector('form');
        categorySelect = document.getElementById('CategoryID');
        fixedCategoryInput = document.getElementById('FixedCategoryName');
        sizeContainer = document.querySelector('[data-field="Size"]');
        sizeSelect = document.getElementById('Size');
        layerContainer = document.getElementById('layerDiv');
        layerSelect = document.getElementById('LayerSelect');
        colorContainer = document.querySelector('[data-field="Color"]');
        colorSelect = document.getElementById('Color');
        itemNameInput = document.getElementById('ItemName');

        isAutoNameEnabled = Boolean(formElement && formElement.dataset.autoName === 'true');
        if (itemNameInput) {
            if (itemNameInput.value && itemNameInput.value.trim().length > 0) {
                userEditedItemName = true;
            }
            itemNameInput.addEventListener('input', function () {
                userEditedItemName = itemNameInput.value.trim().length > 0;
            });
        }

        if (categorySelect && categorySelect.tagName === 'SELECT') {
            categorySelect.addEventListener('change', function () {
                if (sizeSelect) sizeSelect.value = '';
                if (layerSelect) layerSelect.value = '';
                if (colorSelect) colorSelect.value = '';
                updateFieldsForCategory(false);
            });
        }

        if (sizeSelect) {
            sizeSelect.addEventListener('change', function () {
                updateSuggestedItemName();
            });
        }

        if (layerSelect) {
            layerSelect.addEventListener('change', function () {
                const rule = getCatalogRule(getSelectedCategoryName());
                updateColorOptions(rule, '');
                updateSuggestedItemName();
            });
        }

        if (colorSelect) {
            colorSelect.addEventListener('change', function () {
                updateSuggestedItemName();
            });
        }

        if (formElement) {
            formElement.addEventListener('submit', function () {
                [sizeContainer, layerContainer, colorContainer].forEach(function (container) {
                    if (container && container.style.display === 'none') {
                        container.querySelectorAll('input, select').forEach(function (el) {
                            el.value = '';
                            el.disabled = true;
                        });
                    }
                });
            });
        }

        if (!initialValuesApplied) {
            initialValuesApplied = true;
            updateFieldsForCategory(true);
        }
    }

    return {
        init: init,
        updateFieldsForCategory: updateFieldsForCategory
    };
})();

document.addEventListener('DOMContentLoaded', function () {
    InventoryFormModule.init();
});
