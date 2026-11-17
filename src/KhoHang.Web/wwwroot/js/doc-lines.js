// Dòng hàng trên form phiếu nhập / xuất / chuyển kho: thêm, xóa, đánh lại chỉ số, quét mã vạch, lọc vị trí theo kho, tồn khả dụng.
(function () {
    'use strict';

    const table = document.getElementById('lines');
    if (!table) return;

    const tbody = table.querySelector('tbody');
    const template = document.getElementById('line-template');
    // Kho dùng để tính tồn khả dụng: mặc định ô WarehouseId, phiếu chuyển kho dùng FromWarehouseId (data-warehouse)
    const warehouseSelect = document.getElementById(table.dataset.warehouse || 'WarehouseId');
    const quickAdd = document.getElementById('quick-add');
    const showAvailable = table.dataset.available === 'true';
    const nf = new Intl.NumberFormat('vi-VN', { maximumFractionDigits: 4 });

    function rows() {
        return Array.from(tbody.querySelectorAll('tr'));
    }

    // Đặt lại name="Lines[i].X" theo thứ tự dòng để ASP.NET Core bind đúng danh sách
    function reindex() {
        rows().forEach(function (tr, i) {
            tr.querySelectorAll('[name]').forEach(function (el) {
                el.name = el.name.replace(/^Lines\[(\d+|__i__)\]/, 'Lines[' + i + ']');
            });
            const no = tr.querySelector('.line-no');
            if (no) no.textContent = i + 1;
        });
        updateTotal();
    }

    function updateTotal() {
        let total = 0;
        rows().forEach(function (tr) {
            const qty = parseFloat(tr.querySelector('.qty-input')?.value) || 0;
            const price = parseFloat(tr.querySelector('.price-input')?.value) || 0;
            const amount = qty * price;
            const cell = tr.querySelector('.amount');
            if (cell) cell.textContent = nf.format(amount);
            total += amount;
        });
        const totalCell = document.getElementById('lines-total');
        if (totalCell) totalCell.textContent = nf.format(total);
    }

    // Mỗi ô vị trí lọc theo kho ghi trong data-wh-source (id của ô chọn kho), mặc định là kho chính của phiếu
    function filterLocations() {
        tbody.querySelectorAll('.location-select').forEach(function (sel) {
            const src = sel.dataset.whSource ? document.getElementById(sel.dataset.whSource) : warehouseSelect;
            const wh = src ? src.value : '';
            sel.querySelectorAll('option[data-wh]').forEach(function (opt) {
                const visible = opt.dataset.wh === wh;
                opt.hidden = !visible;
                opt.disabled = !visible;
                if (!visible && opt.selected) sel.value = '';
            });
        });
    }

    function refreshAvailable(tr) {
        if (!showAvailable) return;
        const cell = tr.querySelector('.available');
        const productId = tr.querySelector('.product-select')?.value;
        const wh = warehouseSelect ? warehouseSelect.value : '';
        if (!cell) return;
        if (!productId || !wh) {
            cell.textContent = '';
            return;
        }
        fetch('/Inventory/Available?warehouseId=' + encodeURIComponent(wh) + '&productId=' + encodeURIComponent(productId))
            .then(function (r) { return r.json(); })
            .then(function (d) {
                cell.textContent = d.text;
                cell.classList.toggle('text-danger', d.available <= 0);
            })
            .catch(function () { cell.textContent = '?'; });
    }

    function addRow(productId) {
        const fragment = template.content.cloneNode(true);
        tbody.appendChild(fragment);
        const tr = tbody.lastElementChild;
        if (productId) tr.querySelector('.product-select').value = productId;
        reindex();
        filterLocations();
        refreshAvailable(tr);
        return tr;
    }

    document.getElementById('add-line')?.addEventListener('click', function () {
        const tr = addRow();
        tr.querySelector('.product-select')?.focus();
    });

    tbody.addEventListener('click', function (e) {
        const btn = e.target.closest('.remove-line');
        if (!btn) return;
        btn.closest('tr').remove();
        reindex();
    });

    tbody.addEventListener('input', updateTotal);

    tbody.addEventListener('change', function (e) {
        if (e.target.matches('.product-select')) refreshAvailable(e.target.closest('tr'));
    });

    document.querySelectorAll('select[id$="WarehouseId"]').forEach(function (sel) {
        sel.addEventListener('change', function () {
            filterLocations();
            if (sel === warehouseSelect) rows().forEach(refreshAvailable);
        });
    });

    // Quét mã vạch hoặc gõ mã SKU rồi Enter: cộng 1 vào dòng sẵn có hoặc thêm dòng mới
    quickAdd?.addEventListener('keydown', function (e) {
        if (e.key !== 'Enter') return;
        e.preventDefault();
        const code = quickAdd.value.trim().toLowerCase();
        if (!code) return;

        const option = Array.from(template.content.querySelectorAll('.product-select option')).find(function (o) {
            return (o.dataset.sku || '').toLowerCase() === code || (o.dataset.barcode || '').toLowerCase() === code;
        });
        if (!option) {
            quickAdd.classList.add('is-invalid');
            return;
        }
        quickAdd.classList.remove('is-invalid');

        let tr = rows().find(function (r) { return r.querySelector('.product-select').value === option.value; });
        if (tr) {
            const qty = tr.querySelector('.qty-input');
            qty.value = (parseFloat(qty.value) || 0) + 1;
        } else {
            tr = addRow(option.value);
            tr.querySelector('.qty-input').value = 1;
        }
        updateTotal();
        quickAdd.value = '';
    });

    reindex();
    filterLocations();
    rows().forEach(refreshAvailable);
})();
