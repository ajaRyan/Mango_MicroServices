var datatable;
var orderCurrencyFormat = new Intl.NumberFormat('id-ID', { style: 'currency', currency: 'IDR' });

$(function () {
    var url = window.location.search;

    if (url.includes('unpaid') || url.includes('pending')) {
        loadDataTable('unpaid');
    }
    else if (url.includes('approved')) {
        loadDataTable('approved');
    }
    else if (url.includes('inProccess')) {
        loadDataTable('inProccess');
    }
    else if (url.includes('cancelled')) {
        loadDataTable('cancelled');
    }
    else if (url.includes('completed')) {
        loadDataTable('completed');
    }
    else {
        loadDataTable('all');
    }
});

function renderStatusBadge(status) {
    var normalized = (status || '').toUpperCase();
    if (normalized === 'PENDING') {
        return '<span class="shop-badge shop-badge-warning">Unpaid</span>';
    }
    if (normalized === 'APPROVED') {
        return '<span class="shop-badge shop-badge-success">Approved</span>';
    }
    if (normalized === 'INPROCESS') {
        return '<span class="shop-badge shop-badge-info">In Process</span>';
    }
    if (normalized === 'COMPLETED') {
        return '<span class="shop-badge shop-badge-success">Completed</span>';
    }
    if (normalized === 'CANCELLED' || normalized === 'REFUND') {
        return '<span class="shop-badge shop-badge-danger">' + status + '</span>';
    }
    return '<span class="shop-badge">' + (status || '') + '</span>';
}

function loadDataTable(status) {
    datatable = $('#tblData').DataTable({
        ajax: {
            url: '/order/getallorders?status=' + status
        },
        columns: [
            { data: 'orderHeaderId', width: '5%' },
            { data: 'email', width: '22%' },
            { data: 'name', width: '20%' },
            { data: 'phone', width: '13%' },
            {
                data: 'status',
                render: function (data) {
                    return renderStatusBadge(data);
                },
                width: '12%'
            },
            {
                data: 'orderTotal',
                render: function (data) {
                    return '<span class="tabular-nums">' + orderCurrencyFormat.format(Number(data || 0)) + '</span>';
                },
                width: '13%'
            },
            {
                data: 'orderHeaderId',
                render: function (data, type, row) {
                    var isUnpaid = (row.status || '').toUpperCase() === 'PENDING';
                    var actions = '<div class="d-inline-flex align-items-center gap-2">';
                    if (isUnpaid) {
                        actions += '<form method="post" action="/Order/PayOrder/' + data + '" style="display:inline;margin:0;">' +
                            '<button type="submit" class="btn btn-sm btn-primary" aria-label="Pay Order #' + data + '">Pay Now</button>' +
                            '</form>';
                    }
                    actions += '<a href="/Order/OrderDetails/?id=' + data + '" class="btn btn-sm btn-outline" aria-label="Order Details">' +
                        '<i class="bi bi-eye" aria-hidden="true"></i>' +
                        '</a></div>';
                    return actions;
                },
                width: '15%'
            }
        ]
    });
}