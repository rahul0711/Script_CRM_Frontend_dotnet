/* ScriptCRM client helpers + entry-page workflows (every add / edit form is its own page) */
window.crm = (function ($) {
    'use strict';

    // ---------- formatting ----------
    const inr = new Intl.NumberFormat('en-IN', { maximumFractionDigits: 0 });
    const money = v => '₹' + inr.format(Number(v || 0));
    const short = v => {
        v = Number(v || 0);
        if (Math.abs(v) >= 1e7) return '₹' + (v / 1e7).toFixed(2) + ' Cr';
        if (Math.abs(v) >= 1e5) return '₹' + (v / 1e5).toFixed(2) + ' L';
        return money(v);
    };
    const esc = s => $('<div>').text(s == null ? '' : String(s)).html();
    const today = () => new Date(Date.now() - new Date().getTimezoneOffset() * 60000).toISOString().slice(0, 10);

    const stageCls = {
        'New Lead': 'st-new', 'Verification': 'st-verify', 'Documents': 'st-docs', 'Bank Application': 'st-app',
        'Approved': 'st-approved', 'Disbursed': 'st-disbursed', 'Rejected': 'st-rejected', 'Lost': 'st-lost'
    };
    const statusCls = {
        'Pending': 'st-docs', 'Received': 'st-new', 'Verified': 'st-approved', 'Rejected': 'st-rejected',
        'Eligible': 'st-approved', 'Not Eligible': 'st-rejected', 'Logged': 'st-new', 'Under Process': 'st-app',
        'Approved': 'st-approved', 'Disbursed': 'st-disbursed', 'Withdrawn': 'st-lost', 'Full': 'st-disbursed', 'Partial': 'st-docs',
        // tasks
        'Open': 'st-new', 'In Progress': 'st-app', 'Completed': 'st-approved', 'Cancelled': 'st-lost',
        'Reopened': 'st-docs', 'Reassigned': 'st-verify', 'Note': 'st-verify', 'Overdue': 'st-rejected',
        // follow-ups ('Pending' / 'Cancelled' above)
        'Done': 'st-approved'
    };
    const stage = s => `<span class="badge-stage ${stageCls[s] || 'st-lost'}">${esc(s)}</span>`;
    const status = s => `<span class="badge-stage ${statusCls[s] || 'st-lost'}">${esc(s)}</span>`;
    const pri = p => p ? `<span class="text-nowrap"><i class="bi bi-circle-fill pri-${esc(p)}" style="font-size:.5rem;vertical-align:middle"></i> ${esc(p)}</span>` : '';
    const leadLink = (id, text) => `<a href="/Lead/Detail/${id}" class="fw-semibold">${esc(text)}</a>`;

    // ---------- toast ----------
    function toast(msg, ok = true) {
        if (!msg) return;
        const $t = $(`<div class="toast align-items-center text-bg-${ok ? 'dark' : 'danger'} border-0" role="alert">
            <div class="d-flex"><div class="toast-body"><i class="bi ${ok ? 'bi-check-circle text-success' : 'bi-exclamation-triangle'} me-2"></i>${esc(msg)}</div>
            <button type="button" class="btn-close btn-close-white me-2 m-auto" data-bs-dismiss="toast"></button></div></div>`);
        $('#toastHost').append($t);
        const t = new bootstrap.Toast($t[0], { delay: ok ? 3000 : 6000 });
        $t.on('hidden.bs.toast', () => $t.remove());
        t.show();
    }

    $(document).ajaxError(function (e, xhr) {
        if (xhr.status === 401) location.href = '/Account/Login';
        else if (xhr.status >= 500) toast('Server error: ' + (xhr.statusText || 'please try again'), false);
    });

    /** POST and toast the {success, message} result. Resolves only on success. */
    function post(url, data, ajaxOpts) {
        return $.ajax(Object.assign({ url, type: 'POST', data }, ajaxOpts || {})).then(r => {
            toast(r.message, r.success);
            return r.success ? r : $.Deferred().reject(r).promise();
        });
    }

    function confirmPost(question, url, data) {
        return confirm(question) ? post(url, data) : $.Deferred().reject().promise();
    }

    // ---------- page navigation (entry pages) ----------
    /** Only same-site paths ("/x", not "//host" or "/\host") are accepted as return targets. */
    const localUrl = u => (typeof u === 'string' && /^\/(?![\/\\])/.test(u)) ? u : null;
    const returnUrl = () => localUrl(new URLSearchParams(location.search).get('returnUrl'));

    /** Open an entry page, remembering the current page so Save / Cancel come back here. */
    function go(url) {
        const here = location.pathname + location.search;
        location.href = url + (url.indexOf('?') >= 0 ? '&' : '?') + 'returnUrl=' + encodeURIComponent(here);
    }
    function back(fallback) { location.href = returnUrl() || fallback || '/Dashboard'; }

    /** Message shown as a toast on the next page (survives the redirect after saving). */
    function flash(msg) { try { sessionStorage.setItem('crmFlash', msg); } catch (e) { /* storage unavailable */ } }

    $(function () {
        try {
            const m = sessionStorage.getItem('crmFlash');
            if (m) { sessionStorage.removeItem('crmFlash'); toast(m); }
        } catch (e) { /* storage unavailable */ }
        // Cancel / back links on entry pages return to where the user came from
        $('[data-back]').each(function () { $(this).attr('href', returnUrl() || $(this).data('back')); });
    });

    /** POST an entry form; on success flash the message and leave the page; on failure toast and stay. */
    function save($form, url, data, next, ajaxOpts) {
        const $b = $form.find('[type=submit]').prop('disabled', true);
        const label = $b.html();
        $b.html('<span class="spinner-border spinner-border-sm"></span> Saving');
        return $.ajax(Object.assign({ url, type: 'POST', data }, ajaxOpts || {})).then(r => {
            if (!r.success) { toast(r.message, false); return $.Deferred().reject(r).promise(); }
            flash(r.message);
            if (typeof next === 'function') next(r); else back(next);
            return r;
        }).always(() => $b.prop('disabled', false).html(label));
    }

    // ---------- lookups ----------
    const cache = {};
    function lookup(url) {
        if (!cache[url]) cache[url] = $.getJSON(url).fail(() => delete cache[url]);
        return cache[url];
    }
    function fill(sel, url, placeholder, value) {
        const $s = $(sel);
        return lookup(url).then(list => {
            $s.empty().append(`<option value="">${esc(placeholder || '-- Select --')}</option>`);
            list.forEach(x => $s.append(new Option(x.Text, x.Id)));
            if (value != null) $s.val(String(value));
            return list;
        });
    }
    function fillLookups($scope) {
        const ps = [];
        $scope.find('select[data-lookup]').each(function () {
            ps.push(fill(this, $(this).data('lookup'), $(this).data('placeholder')));
        });
        return $.when.apply($, ps);
    }

    // ---------- form helpers ----------
    function formObj($f) {
        const o = {};
        $f.serializeArray().forEach(x => o[x.name] = x.value);
        $f.find('input[type=checkbox][name]').each(function () { o[this.name] = this.checked; });
        return o;
    }
    function populate($f, data) {
        Object.keys(data || {}).forEach(k => {
            const $el = $f.find(`[name="${k}"]`);
            if (!$el.length || data[k] === undefined) return;
            if ($el.is(':checkbox')) $el.prop('checked', !!data[k]);
            else if ($el.is(':radio')) $el.filter(`[value="${data[k]}"]`).prop('checked', true);
            else $el.val(data[k] == null ? '' : (data[k] === 0 && $el.attr('type') === 'number' && k !== 'LeadId' ? '' : data[k]));
        });
    }
    function resetForm($f) {
        $f[0].reset();
        $f.find('input[type=hidden]').val(function () { return /Id$/.test(this.name) ? '0' : ''; });
    }

    // ---------- optional profile photo on an entry form ([data-photo] block) ----------
    const PHOTO_MAX = 5 * 1024 * 1024;
    /**
     * Wires the photo picker inside $f. Call after the form is reset.
     * Returns { set(url) – show the saved photo, formData(obj) – FormData of the fields + chosen photo }.
     */
    function photoField($f) {
        const $w = $f.find('[data-photo]'), $in = $w.find('input[type=file]'), $rm = $w.find('[data-photo-remove]'),
              $pv = $w.find('.photo-preview'), $flag = $w.find('[name=removePhoto]'), $lbl = $w.find('[data-photo-label]');
        let saved = '', blobUrl = null;
        function show(url) {
            if (blobUrl && url !== blobUrl) { URL.revokeObjectURL(blobUrl); blobUrl = null; }
            $pv.empty().append(url ? $('<img alt="">').attr('src', url) : '<i class="bi bi-person"></i>');
            $rm.prop('hidden', !url);
            $lbl.text(url ? 'Change photo' : 'Upload photo');
        }
        $in.on('change', function () {
            const file = this.files[0];
            if (!file) return;
            if (!/^image\/(jpeg|png|webp)$/.test(file.type)) { this.value = ''; return toast('Photo must be a JPG, PNG or WEBP image.', false); }
            if (file.size > PHOTO_MAX) { this.value = ''; return toast('Photo must be 5 MB or smaller.', false); }
            $flag.val('false');
            const u = URL.createObjectURL(file);
            show(u);
            blobUrl = u;
        });
        // Remove: clears a newly chosen file, and marks an already saved photo for deletion on save
        $rm.on('click', () => { $in.val(''); $flag.val(saved ? 'true' : 'false'); show(''); });
        $flag.val('false');
        return {
            set(url) { saved = url || ''; $flag.val('false'); show(saved); },
            formData(o) {
                const fd = new FormData();
                Object.keys(o).forEach(k => fd.append(k, o[k] == null ? '' : o[k]));
                if ($in[0].files[0]) fd.append('photo', $in[0].files[0]);
                return fd;
            }
        };
    }
    const multipart = { processData: false, contentType: false };

    // ---------- DataTables ----------
    function grid(sel, url, columns, opts) {
        opts = opts || {};
        return new DataTable(sel, Object.assign({
            serverSide: true,
            processing: true,
            ajax: {
                url, type: 'POST',
                data: d => Object.assign(d, typeof opts.data === 'function' ? opts.data() : (opts.data || {}))
            },
            columns,
            order: opts.order || [],
            pageLength: 25,
            lengthMenu: [10, 25, 50, 100],
            scrollX: true,
            autoWidth: false,
            search: { search: opts.search || '' },
            language: { search: '', searchPlaceholder: 'Search…', emptyTable: 'No records found', processing: 'Loading…' }
        }, opts.dt || {}));
    }

    // ---------- colour tone of a filter pill (stage name or list view key) ----------
    const toneMap = {
        '': 't-slate', all: 't-slate',
        'New Lead': 't-sky', 'Verification': 't-purple', 'Documents': 't-amber', 'Bank Application': 't-indigo',
        'Approved': 't-teal', 'Disbursed': 't-green', 'Rejected': 't-red', 'Lost': 't-grey',
        today: 't-sky', overdue: 't-red', upcoming: 't-purple', pending: 't-amber', done: 't-green', completed: 't-green',
        cancelled: 't-grey', open: 't-indigo', progress: 't-purple', none: 't-purple', never: 't-grey'
    };
    const tone = key => toneMap[key] || 't-slate';

    // ---------- card lists (same server endpoints as the grids) ----------
    /**
     * Card grid with search box and paging.
     * o: { el, url, card: row => html, data: () => filters, pageSize, search, placeholder, empty, onLoad: (resp) => {} }
     * Returns { reload(keepPage), setSearch(text) }.
     */
    function cardGrid(o) {
        const size = o.pageSize || 24;
        let page = 0, search = o.search || '', timer = null, total = 0;
        const $host = $(o.el).html(`
            <div class="rec-bar">
                <div class="rec-search"><i class="bi bi-search"></i><input type="search" class="form-control form-control-sm" placeholder="${esc(o.placeholder || 'Search…')}" /></div>
                <span class="small text-muted rec-count"></span>
            </div>
            <div class="rec-grid"></div>
            <div class="rec-pager"></div>`);
        const $grid = $host.find('.rec-grid'), $in = $host.find('input').val(search);
        $in.on('input', () => { clearTimeout(timer); timer = setTimeout(() => { search = $in.val().trim(); page = 0; load(); }, 300); });

        function load() {
            $grid.addClass('loading');
            const d = Object.assign({ draw: 1, start: page * size, length: size, 'search[value]': search }, typeof o.data === 'function' ? o.data() : (o.data || {}));
            return $.ajax({ url: o.url, type: 'POST', data: d }).then(r => {
                const rows = r.data || [];
                total = r.recordsFiltered || 0;
                if (!rows.length && page > 0) { page--; return load(); }   // last card of a page was deleted
                $grid.html(rows.length ? rows.map(o.card).join('')
                    : `<div class="rec-empty crm-card"><div class="empty"><i class="bi ${o.emptyIcon || 'bi-inbox'}"></i>${esc(o.empty || 'No records found')}</div></div>`);
                const from = total ? page * size + 1 : 0, to = page * size + rows.length;
                $host.find('.rec-count').text(total ? `${total} record${total === 1 ? '' : 's'}` : '');
                $host.find('.rec-pager').html(total > size ? `
                    <span class="small text-muted">Showing ${from}–${to} of ${total}</span>
                    <div class="btn-group btn-group-sm">
                        <button class="btn btn-ghost" data-p="-1" ${page === 0 ? 'disabled' : ''}><i class="bi bi-chevron-left"></i> Previous</button>
                        <button class="btn btn-ghost" data-p="1" ${to >= total ? 'disabled' : ''}>Next <i class="bi bi-chevron-right"></i></button>
                    </div>` : '');
                if (o.onLoad) o.onLoad(r);
                return r;
            }).always(() => $grid.removeClass('loading'));
        }
        $host.on('click', '.rec-pager [data-p]', function () {
            page += Number($(this).data('p'));
            load().then(() => $host[0].scrollIntoView({ behavior: 'smooth', block: 'start' }));
        });
        load();
        return {
            reload: keepPage => { if (!keepPage) page = 0; return load(); },
            setSearch: text => { search = text || ''; $in.val(search); page = 0; return load(); }
        };
    }

    /** Phone + WhatsApp links for a card. */
    function contactLinks(mobile) {
        if (!mobile) return '';
        const digits = String(mobile).replace(/\D/g, '');
        const wa = digits.length === 10 ? '91' + digits : digits;
        return `<a class="tel" href="tel:${esc(mobile)}"><i class="bi bi-telephone-fill"></i> ${esc(mobile)}</a>
                <a class="wa" href="https://wa.me/${wa}" target="_blank" rel="noopener"><i class="bi bi-chat-text"></i> WhatsApp</a>`;
    }

    // ---------- select2 pickers ----------
    function picker($sel, url, $parent, extra) {
        if ($sel.hasClass('select2-hidden-accessible')) $sel.select2('destroy');
        $sel.empty().select2({
            theme: 'bootstrap-5', width: '100%', dropdownParent: $parent && $parent.length ? $parent : $(document.body),
            placeholder: $sel.data('placeholder') || 'Type to search…', allowClear: true,
            ajax: {
                url, delay: 250,
                data: p => Object.assign({ q: p.term || '' }, extra || {}),
                processResults: d => ({ results: d.map(x => ({ id: x.Id, text: x.Text })) })
            }
        });
    }
    function setPicked($sel, id, text) {
        $sel.empty().append(new Option(text, id, true, true)).trigger('change');
    }

    /** Fixed lead (opened from a lead) vs searchable picker (opened from a module list). */
    function leadContext($scope, field, leadId, leadText, stages) {
        const $sel = $scope.find(`select[name="${field}"]`);
        if (leadId) {
            if ($sel.hasClass('select2-hidden-accessible')) $sel.select2('destroy');
            $sel.empty().append(new Option(leadText || ('Lead #' + leadId), leadId, true, true));
            $scope.find('.lead-pick').hide();
            $scope.find('.lead-fixed').show().html('<i class="bi bi-person-vcard me-1"></i>' + esc(leadText || ('Lead #' + leadId)));
        } else {
            $scope.find('.lead-pick').show();
            $scope.find('.lead-fixed').hide();
            picker($sel, '/Lookup/Leads', null, { stages: stages || '' });
        }
        return $sel;
    }

    /** Kept for pages that still use small Bootstrap dialogs for non-entry UI. */
    function modal(id) { return bootstrap.Modal.getOrCreateInstance(document.getElementById(id)); }

    // =====================================================================
    // Navigators - every "add / edit" button opens an entry page.
    // (Signatures kept so existing callers keep working; callbacks are not needed any more.)
    // =====================================================================
    const openLeadForm = leadId => go(leadId ? '/Lead/Entry/' + leadId : '/Lead/Entry');
    const openVerification = leadId => go('/Verification/Entry' + (leadId ? '?leadId=' + leadId : ''));
    const openUpload = (leadId, leadText, onSaved, docTypeId) =>
        go('/Document/Upload?leadId=' + (leadId || 0) + (docTypeId ? '&docTypeId=' + docTypeId : ''));
    function openApplication(o) {
        o = o || {};
        go(o.applicationId ? '/Application/Entry/' + o.applicationId : '/Application/Entry' + (o.leadId ? '?leadId=' + o.leadId : ''));
    }
    const openDecision = (row, onSaved, preset) =>
        go('/Approval/Decide/' + row.ApplicationId + (preset ? '?preset=' + encodeURIComponent(preset) : ''));
    function openDisbursement(o) {
        o = o || {};
        go(o.disbursementId ? '/Disbursement/Entry/' + o.disbursementId
            : '/Disbursement/Entry' + (o.applicationId ? '?applicationId=' + o.applicationId : ''));
    }

    // =====================================================================
    // 1. Lead entry page
    // =====================================================================
    function initLeadForm(leadId) {
        const $f = $('#frmLead');
        resetForm($f);
        const photo = photoField($f);
        fillLookups($f).then(() => {
            if (!leadId) { $f.find('[name=LeadDate]').val(today()); return; }
            $.getJSON('/Lead/LeadGet', { id: leadId }).then(r => {
                if (!r.success) return toast(r.message, false);
                populate($f, Object.assign({}, r.data, { PhotoUrl: undefined }));
                $f.find('[name=AssignedTo]').val(r.data.AssignedTo || '');
                $f.find('[name=LoanTypeId]').val(r.data.LoanTypeId || '');
                photo.set(r.data.PhotoUrl);
            });
        });
        $f.on('submit', function (e) {
            e.preventDefault();
            save($f, '/Lead/LeadSave', photo.formData(formObj($f)), r => {
                if (leadId) back('/Lead/Detail/' + leadId);
                else location.href = '/Lead/Detail/' + r.id;   // new lead -> its record page
            }, multipart);
        });
    }

    // =====================================================================
    // 2. Verification & eligibility entry page
    // =====================================================================
    function eligibleCalc() {
        const $f = $('#frmVerify');
        const n = k => Number($f.find(`[name=${k}]`).val() || 0);
        const cap = n('MonthlyIncome') * n('FoirPct') / 100 - n('ExistingEmi');
        const r = n('RoiAssumed') / 1200, t = n('TenureMonths');
        let amt = 0;
        if (cap > 0 && t > 0) amt = r > 0 ? cap * (Math.pow(1 + r, t) - 1) / (r * Math.pow(1 + r, t)) : cap * t;
        $('#vEligible').text(money(Math.round(amt)));
        $('#vEmiCap').text('EMI capacity ' + money(Math.max(0, cap)) + ' / month');
        const cibil = n('CibilScore');
        let hint = '';
        if (cibil && cibil < 650) hint = '<span class="text-danger">CIBIL below 650 – most lenders will decline.</span>';
        else if (cap <= 0 && n('MonthlyIncome') > 0) hint = '<span class="text-danger">No EMI capacity left at this FOIR.</span>';
        else if (amt > 0) hint = '<span class="text-success">Profile looks eligible.</span>';
        $('#vHint').html(hint);
    }
    function loadVerification(leadId) {
        const $f = $('#frmVerify');
        return $.getJSON('/Verification/VerificationGet', { leadId }).then(r => {
            if (!r.success) return toast(r.message, false);
            const d = r.data, keepLead = $f.find('[name=LeadId]').val();
            populate($f, Object.assign({}, d, { LeadId: undefined }));
            $f.find('[name=LeadId]').val(keepLead);
            $f.find('[name=CibilScore]').val(d.CibilScore || '');
            $('#vBy').text(d.VerifiedOn ? `Last verified by ${d.VerifiedByName} on ${d.VerifiedOn}` : '');
            eligibleCalc();
        });
    }
    function initVerification(leadId, leadText) {
        const $f = $('#frmVerify');
        $f[0].reset();
        const $sel = leadContext($f, 'LeadId', leadId, leadText, 'New Lead,Verification,Documents');
        $sel.on('change', function () { if (this.value) loadVerification(this.value); });
        $f.on('input', 'input', eligibleCalc);
        eligibleCalc();
        if (leadId) loadVerification(leadId);
        $f.on('submit', function (e) {
            e.preventDefault();
            save($f, '/Verification/VerificationSave', formObj($f), () => back(leadId ? '/Lead/Detail/' + leadId : '/Verification/Index'));
        });
    }

    // =====================================================================
    // 3. Document upload / reject entry pages
    // =====================================================================
    function initUpload(leadId, leadText, docTypeId) {
        const $f = $('#frmUpload');
        $f[0].reset();
        leadContext($f, 'leadId', leadId, leadText, '');
        fillLookups($f).then(() => { if (docTypeId) $f.find('[name=docTypeId]').val(docTypeId); });
        $f.on('submit', function (e) {
            e.preventDefault();
            save($f, '/Document/DocumentUpload', new FormData(this), leadId ? '/Lead/Detail/' + leadId : '/Document/Index',
                { processData: false, contentType: false });
        });
    }
    function initDocReject(docId, leadId) {
        const $f = $('#frmReject');
        $f.on('submit', function (e) {
            e.preventDefault();
            save($f, '/Document/DocumentStatus', { id: docId, status: 'Rejected', remarks: $f.find('[name=remarks]').val() },
                leadId ? '/Lead/Detail/' + leadId : '/Document/Index');
        });
    }
    /** Verify posts directly; Reject needs a reason so it opens its entry page. */
    function docStatus(id, st, onDone) {
        if (st === 'Rejected') return go('/Document/Reject/' + id);
        post('/Document/DocumentStatus', { id, status: st }).then(r => onDone && onDone(r));
    }

    // =====================================================================
    // 4. Bank / NBFC application entry page
    // =====================================================================
    function initApplication(o) {
        o = o || {};
        const $f = $('#frmApplication');
        resetForm($f);
        fillLookups($f).then(() => {
            if (o.applicationId) {
                $.getJSON('/Application/ApplicationGet', { id: o.applicationId }).then(r => {
                    if (!r.success) return toast(r.message, false);
                    leadContext($f, 'LeadId', r.data.LeadId, r.data.LeadText);
                    populate($f, r.data);
                    $f.find('[name=LeadId]').val(r.data.LeadId);
                    o.leadId = o.leadId || r.data.LeadId;
                });
                return;
            }
            leadContext($f, 'LeadId', o.leadId, o.leadText, 'Verification,Documents,Bank Application,Approved,Rejected');
            $f.find('[name=LoginDate]').val(today());
            if (o.leadId) {   // pre-fill amount / tenure from the lead
                $.getJSON('/Lead/LeadGet', { id: o.leadId }).then(r => {
                    if (!r.success) return;
                    if (r.data.RequiredAmount) $f.find('[name=AppliedAmount]').val(r.data.RequiredAmount);
                    if (r.data.TenureMonths) $f.find('[name=TenureMonths]').val(r.data.TenureMonths);
                });
            }
        });
        $f.on('submit', function (e) {
            e.preventDefault();
            save($f, '/Application/ApplicationSave', formObj($f), o.leadId ? '/Lead/Detail/' + o.leadId : '/Application/Index');
        });
    }

    // =====================================================================
    // 5. Approval / rejection entry page
    // =====================================================================
    function decisionToggle() {
        const v = $('#frmDecision [name=Decision]:checked').val();
        $('#frmDecision .d-approve').toggle(v === 'Approved');
        $('#frmDecision .d-reject').toggle(v === 'Rejected');
        $('#frmDecision .d-date').toggle(v === 'Approved' || v === 'Rejected');
    }
    function initDecision(applicationId, preset) {
        const $f = $('#frmDecision');
        $f[0].reset();
        $f.find('[name=ApplicationId]').val(applicationId);
        $f.on('change', '[name=Decision]', decisionToggle);
        $f.find(`[name=Decision][value="${preset || 'Approved'}"]`).prop('checked', true);
        decisionToggle();
        $.post('/Application/ApplicationGetData', { applicationId, draw: 1, start: 0, length: 1 }).then(res => {
            const row = res.data && res.data[0];
            if (!row) { $('#dInfo').html('<span class="text-danger">Application not found.</span>'); $f.find('[type=submit]').prop('disabled', true); return; }
            $('#dInfo').html(`<div class="d-flex flex-wrap gap-4">
                <div><span class="text-muted">Customer</span><br><a href="/Lead/Detail/${row.LeadId}" class="fw-bold">${esc(row.CustomerName)}</a> <span class="text-muted">${esc(row.LeadNo)}</span></div>
                <div><span class="text-muted">Lender</span><br><b>${esc(row.BankName)}</b></div>
                <div><span class="text-muted">Ref no</span><br><b>${esc(row.ApplicationNo || '-')}</b></div>
                <div><span class="text-muted">Applied</span><br><b>${money(row.AppliedAmount)}</b></div>
                <div><span class="text-muted">Logged on</span><br><b>${esc(row.LoginDate)}</b> <span class="text-muted">(${row.AgeingDays}d)</span></div>
                <div><span class="text-muted">Status</span><br>${status(row.Status)}</div></div>`);
            $f.find('[name=SanctionAmount]').val(row.SanctionAmount || row.AppliedAmount || '');
            $f.find('[name=Roi]').val(row.Roi || '');
            $f.find('[name=TenureMonths]').val(row.TenureMonths || '');
            $f.find('[name=ProcessingFee]').val(row.ProcessingFee || '');
            if (row.RejectionReason) $f.find('[name=RejectionReason]').val(row.RejectionReason);
        });
        $f.find('[name=DecisionDate]').val(today());
        $f.on('submit', function (e) {
            e.preventDefault();
            save($f, '/Approval/Decision', formObj($f), '/Approval/Index');
        });
    }

    // =====================================================================
    // 6. Disbursement entry page
    // =====================================================================
    let dsInfo = null;
    function loadAppInfo(appId, isEdit) {
        const $f = $('#frmDisburse');
        return $.getJSON('/Disbursement/ApplicationInfo', { applicationId: appId }).then(r => {
            if (!r.success) return toast(r.message, false);
            dsInfo = r.data;
            const box = (l, v, c) => `<div class="col"><div class="elig-box py-2"><div class="text-muted">${l}</div><div class="fw-bold ${c || ''}">${v}</div></div></div>`;
            $('#dsInfo').html(box('Lender', esc(dsInfo.BankName)) + box('Sanctioned', money(dsInfo.SanctionAmount)) +
                box('Already disbursed', money(dsInfo.AlreadyDisbursed)) + box('Balance', money(dsInfo.Balance), 'text-success'));
            if (!isEdit) {
                $f.find('[name=DisbursedAmount]').val(dsInfo.Balance > 0 ? dsInfo.Balance : '');
                $f.find('[name=EmiAmount]').val(dsInfo.EmiEstimate || '');
                $f.find('[name=CommissionPct]').val(dsInfo.CommissionPct || '');
                commCalc();
            }
        });
    }
    function commCalc() {
        const $f = $('#frmDisburse');
        const amt = Number($f.find('[name=DisbursedAmount]').val() || 0), pct = Number($f.find('[name=CommissionPct]').val() || 0);
        $f.find('[name=CommissionAmount]').val(amt && pct ? (amt * pct / 100).toFixed(2) : '');
    }
    function initDisbursement(o) {
        o = o || {};
        const $f = $('#frmDisburse');
        resetForm($f); $('#dsInfo').empty();
        const $sel = $f.find('[name=ApplicationId]');
        $f.on('input', '[name=DisbursedAmount], [name=CommissionPct]', commCalc);
        $f.on('submit', function (e) {
            e.preventDefault();
            save($f, '/Disbursement/DisbursementSave', formObj($f), '/Disbursement/Index');
        });
        if (o.disbursementId) {
            $.getJSON('/Disbursement/DisbursementGet', { id: o.disbursementId }).then(r => {
                if (!r.success) return toast(r.message, false);
                $sel.empty().append(new Option('Application #' + r.data.ApplicationId, r.data.ApplicationId, true, true));
                $f.find('.app-pick').hide();
                populate($f, r.data);
                loadAppInfo(r.data.ApplicationId, true);
            });
            return;
        }
        $f.find('[name=DisbursementDate]').val(today());
        if (o.applicationId) {
            $sel.empty().append(new Option('', o.applicationId, true, true));
            $f.find('.app-pick').hide();
            loadAppInfo(o.applicationId);
        } else {
            $f.find('.app-pick').show();
            picker($sel, '/Lookup/ApprovedApplications');
            $sel.on('change', function () { if (this.value) loadAppInfo(this.value); });
        }
    }

    // =====================================================================
    // Stage change (board / record page). Lost / Rejected need a reason -> entry page.
    // =====================================================================
    function changeStage(leadId, stg, onDone, onCancel) {
        if (stg === 'Lost' || stg === 'Rejected') return go('/Lead/Close/' + leadId + '?stage=' + encodeURIComponent(stg));
        post('/Lead/ChangeStage', { leadId, stage: stg }).then(r => onDone && onDone(r), () => onCancel && onCancel());
    }
    function initClose(leadId, stg) {
        const $f = $('#frmReason');
        $f.on('submit', function (e) {
            e.preventDefault();
            save($f, '/Lead/ChangeStage', { leadId, stage: stg, reason: $f.find('[name=reason]').val() }, '/Lead/Detail/' + leadId);
        });
    }

    return {
        money, short, esc, today, stage, status, pri, leadLink, toast, post, confirmPost, fill, fillLookups, lookup,
        formObj, populate, resetForm, photoField, multipart, grid, cardGrid, contactLinks, tone, picker, setPicked, modal, go, back, flash, save, returnUrl,
        openLeadForm, openVerification, openUpload, docStatus, openApplication, openDecision, openDisbursement, changeStage,
        initLeadForm, initVerification, initUpload, initDocReject, initApplication, initDecision, initDisbursement, initClose
    };
})(jQuery);
