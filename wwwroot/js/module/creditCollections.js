// Credit Collections - Update Payment Status
const CreditCollectionsModule = (function () {
    function initialize() {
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

                if (!confirm(`Are you sure you want to mark this sale as ${newStatus}?`)) {
                    return;
                }

                $button.prop('disabled', true).html('<i class="fa-solid fa-spinner fa-spin"></i> Updating...');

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
                            alert(response.message);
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
    }

    // Public API
    return {
        init: initialize
    };
})();
