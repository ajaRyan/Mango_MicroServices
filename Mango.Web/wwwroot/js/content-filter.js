document.addEventListener('DOMContentLoaded', () => {
	const forms = Array.from(document.querySelectorAll('[data-content-filter]'));
	forms.forEach(initContentFilter);
});

function initContentFilter(form) {
	const mode = form.getAttribute('data-content-filter');
	const container = form.closest('[data-filter-scope]') || document;
	const tableWrap = container.querySelector('[data-filter-table-wrap]');
	const tbody = container.querySelector('[data-filter-tbody]');
	if (!tbody) return;

	const rows = Array.from(tbody.querySelectorAll('[data-filter-row]'));
	const countEl = container.querySelector('[data-filter-count]');
	const emptyEl = container.querySelector('[data-filter-empty]');
	const resetButtons = Array.from(container.querySelectorAll('[data-filter-reset]'));
	const itemSingular = form.getAttribute('data-item-singular') || 'item';
	const itemPlural = form.getAttribute('data-item-plural') || 'items';

	const getField = (name) => form.querySelector(`[data-filter-field="${name}"]`);
	const parseNumber = (value) => {
		if (value === null || value === undefined) return null;
		const trimmed = String(value).trim();
		if (!trimmed) return null;
		const parsed = Number(trimmed);
		return Number.isFinite(parsed) ? parsed : null;
	};

	const syncUrl = (paramsMap) => {
		if (!window.history || !window.history.replaceState) return;
		const url = new URL(window.location.href);
		Object.entries(paramsMap).forEach(([key, value]) => {
			if (value && value !== 'default' && value !== 'all') {
				url.searchParams.set(key, value);
			} else {
				url.searchParams.delete(key);
			}
		});
		window.history.replaceState({}, '', url.pathname + (url.search ? url.search : '') + url.hash);
	};

	const sortRows = (sortKey) => {
		const sorted = [...rows];
		sorted.sort((a, b) => {
			const idxA = Number(a.getAttribute('data-original-index') || 0);
			const idxB = Number(b.getAttribute('data-original-index') || 0);

			if (mode === 'products') {
				const nameA = a.getAttribute('data-name') || '';
				const nameB = b.getAttribute('data-name') || '';
				const catA = a.getAttribute('data-category') || '';
				const catB = b.getAttribute('data-category') || '';
				const priceA = Number(a.getAttribute('data-price') || 0);
				const priceB = Number(b.getAttribute('data-price') || 0);

				switch (sortKey) {
					case 'name_asc': return nameA.localeCompare(nameB);
					case 'name_desc': return nameB.localeCompare(nameA);
					case 'price_asc': return priceA - priceB;
					case 'price_desc': return priceB - priceA;
					case 'category_asc': return catA.localeCompare(catB) || nameA.localeCompare(nameB);
					default: return idxA - idxB;
				}
			}

			if (mode === 'coupons') {
				const codeA = a.getAttribute('data-code') || '';
				const codeB = b.getAttribute('data-code') || '';
				const discA = Number(a.getAttribute('data-discount') || 0);
				const discB = Number(b.getAttribute('data-discount') || 0);
				const minA = Number(a.getAttribute('data-min-order') || 0);
				const minB = Number(b.getAttribute('data-min-order') || 0);

				switch (sortKey) {
					case 'code_asc': return codeA.localeCompare(codeB);
					case 'code_desc': return codeB.localeCompare(codeA);
					case 'discount_desc': return discB - discA;
					case 'discount_asc': return discA - discB;
					case 'min_order_asc': return minA - minB;
					case 'min_order_desc': return minB - minA;
					default: return idxA - idxB;
				}
			}

			return idxA - idxB;
		});

		const fragment = document.createDocumentFragment();
		sorted.forEach((row) => fragment.appendChild(row));
		tbody.appendChild(fragment);
	};

	const applyFilter = () => {
		let visibleCount = 0;
		let hasActiveFilter = false;
		const urlParams = {};

		if (mode === 'products') {
			const q = (getField('q')?.value || '').trim().toLowerCase();
			const category = (getField('category')?.value || 'all').trim();
			const minPriceRaw = (getField('minPrice')?.value || '').trim();
			const maxPriceRaw = (getField('maxPrice')?.value || '').trim();
			const sort = (getField('sort')?.value || 'default').trim();

			const minPrice = parseNumber(minPriceRaw);
			const maxPrice = parseNumber(maxPriceRaw);

			hasActiveFilter = Boolean(q || (category && category !== 'all') || minPrice !== null || maxPrice !== null || sort !== 'default');
			urlParams.q = q;
			urlParams.category = category;
			urlParams.minPrice = minPriceRaw;
			urlParams.maxPrice = maxPriceRaw;
			urlParams.sort = sort;

			sortRows(sort);

			rows.forEach((row) => {
				const name = row.getAttribute('data-name') || '';
				const cat = row.getAttribute('data-category') || '';
				const desc = row.getAttribute('data-description') || '';
				const price = Number(row.getAttribute('data-price') || 0);

				const matchesQuery = !q || name.includes(q) || cat.toLowerCase().includes(q) || desc.includes(q);
				const matchesCategory = category === 'all' || cat.toLowerCase() === category.toLowerCase();
				const matchesMin = minPrice === null || price >= minPrice;
				const matchesMax = maxPrice === null || price <= maxPrice;

				const visible = matchesQuery && matchesCategory && matchesMin && matchesMax;
				row.hidden = !visible;
				if (visible) visibleCount++;
			});
		} else if (mode === 'coupons') {
			const q = (getField('q')?.value || '').trim().toLowerCase();
			const minDiscountRaw = (getField('minDiscount')?.value || '').trim();
			const maxDiscountRaw = (getField('maxDiscount')?.value || '').trim();
			const maxMinOrderRaw = (getField('maxMinOrder')?.value || '').trim();
			const sort = (getField('sort')?.value || 'default').trim();

			const minDiscount = parseNumber(minDiscountRaw);
			const maxDiscount = parseNumber(maxDiscountRaw);
			const maxMinOrder = parseNumber(maxMinOrderRaw);

			hasActiveFilter = Boolean(q || minDiscount !== null || maxDiscount !== null || maxMinOrder !== null || sort !== 'default');
			urlParams.q = q;
			urlParams.minDiscount = minDiscountRaw;
			urlParams.maxDiscount = maxDiscountRaw;
			urlParams.maxMinOrder = maxMinOrderRaw;
			urlParams.sort = sort;

			sortRows(sort);

			rows.forEach((row) => {
				const code = row.getAttribute('data-code') || '';
				const discount = Number(row.getAttribute('data-discount') || 0);
				const minOrder = Number(row.getAttribute('data-min-order') || 0);

				const matchesQuery = !q || code.includes(q);
				const matchesMinDiscount = minDiscount === null || discount >= minDiscount;
				const matchesMaxDiscount = maxDiscount === null || discount <= maxDiscount;
				const matchesMaxMinOrder = maxMinOrder === null || minOrder <= maxMinOrder;

				const visible = matchesQuery && matchesMinDiscount && matchesMaxDiscount && matchesMaxMinOrder;
				row.hidden = !visible;
				if (visible) visibleCount++;
			});
		}

		if (countEl) {
			const total = rows.length;
			const label = total === 1 ? itemSingular : itemPlural;
			countEl.textContent = visibleCount === total
				? `Showing ${total} ${label}`
				: `Showing ${visibleCount} of ${total} ${label}`;
		}

		if (tableWrap) {
			tableWrap.hidden = visibleCount === 0;
		}
		if (emptyEl) {
			emptyEl.hidden = visibleCount > 0;
		}

		resetButtons.forEach((btn) => {
			if (btn.hasAttribute('data-filter-reset-inline')) {
				btn.disabled = !hasActiveFilter;
			}
		});

		syncUrl(urlParams);
	};

	const resetFilters = () => {
		form.querySelectorAll('[data-filter-field]').forEach((field) => {
			if (field.tagName === 'SELECT') {
				field.value = field.getAttribute('data-default-value') || field.options[0]?.value || '';
			} else {
				field.value = '';
			}
		});
		applyFilter();
	};

	form.addEventListener('input', applyFilter);
	form.addEventListener('change', applyFilter);
	form.addEventListener('submit', (event) => {
		event.preventDefault();
		applyFilter();
	});

	resetButtons.forEach((btn) => {
		btn.addEventListener('click', resetFilters);
	});

	applyFilter();
}

