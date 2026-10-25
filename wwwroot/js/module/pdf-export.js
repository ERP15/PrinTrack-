// PDF export functionality for reports
const PdfExportModule = (function () {
    function initializeAdminExport() {
        const exportPdfBtn = document.getElementById("exportPdfBtn");
        if (exportPdfBtn) {
            exportPdfBtn.addEventListener("click", function () {
                const startInput = document.getElementById("startDate");
                const endInput = document.getElementById("endDate");
                const paymentMethodSelect = document.querySelector("select[name='paymentMethod']");

                const startDate = startInput ? startInput.value : '';
                const endDate = endInput ? endInput.value : '';
                const paymentMethod = paymentMethodSelect ? paymentMethodSelect.value : '';

                let url = "/Admin/SalesReportPDF?";
                if (startDate) {
                    url += `startDate=${startDate}&`;
                }

                if (endDate) {
                    url += `endDate=${endDate}`;
                }

                if (paymentMethod) {
                    url += `&paymentMethod=${paymentMethod}`;
                }
                window.location.href = url;
            });
        }
    }

    function initializeStaffExport() {
        const staffExportPdfBtn = document.getElementById("staffExportPdfBtn");
        if (staffExportPdfBtn) {
            staffExportPdfBtn.addEventListener("click", function () {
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
    }

    // Public API
    return {
        initAdmin: initializeAdminExport,
        initStaff: initializeStaffExport
    };
})();