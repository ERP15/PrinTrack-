// Credit Collections - Update Payment Status
const CreditCollectionsModule = (function () {
    function initialize() {
        $(document).ready(function () {
            $('.updateStatus').on('click', function (e) {
                e.preventDefault();

                const saleId = $(this).data('sale-id');
                const newStatus = $(this).data('status');
                const $button = $(this);
                const originalHtml = $button.html();

                if (!saleId || !newStatus) {
                    alert('Invalid sale ID or status');
                    return;
                }

                let paymentAmount = null;
                if (newStatus === 'Partial') {
                    const input = prompt('Enter partial payment amount (₱):');
                    if (input === null) {
                        return;
                    }

                    paymentAmount = parseFloat(input.trim());
                    if (!Number.isFinite(paymentAmount) || paymentAmount <= 0) {
                        alert('Please enter a valid payment amount greater than 0.');
                        return;
                    }
                } else {
                    if (!confirm(`Are you sure you want to mark this sale as ${newStatus}?`)) {
                        return;
                    }
                }

                const token = $('input[name="__RequestVerificationToken"]').val();
                const postData = {
                    __RequestVerificationToken: token,
                    SaleID: saleId,
                    status: newStatus
                };

                if (paymentAmount !== null) {
                    postData.amount = paymentAmount;
                }

                $button.prop('disabled', true).html('<i class="fa-solid fa-spinner fa-spin"></i> Updating...');

                $.ajax({
                    url: '/Admin/UpdateCreditCollectionStatus',
                    type: 'POST',
                    dataType: 'json',
                    data: postData,
                    headers: {
                        'RequestVerificationToken': token
                    },
                    success: function (response) {
                        if (response.success) {
                            alert(response.message);
                            location.reload();
                        } else {
                            alert('Error: ' + response.message);
                            $button.prop('disabled', false).html(originalHtml);
                        }
                    },
                    error: function (xhr, status, error) {
                        console.error('AJAX Error:', error);
                        const message = xhr.responseJSON?.message || 'An error occurred while updating the status.';
                        alert(message);
                        $button.prop('disabled', false).html(originalHtml);
                    }
                });
            });
        });
    }

    // Public API
    return {
        init: initialize
    };
})();
