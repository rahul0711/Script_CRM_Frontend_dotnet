/* HR & attendance client helpers (depends on crm.js) */
window.hr = (function ($) {
    'use strict';

    const empStatusCls = { 'Active': 'st-approved', 'Inactive': 'st-lost', 'Resigned': 'st-docs', 'Terminated': 'st-rejected' };
    const empStatus = s => `<span class="badge-stage ${empStatusCls[s] || 'st-lost'}">${crm.esc(s)}</span>`;
    const empLink = (id, text) => `<a href="/Employee/Details/${id}" class="fw-semibold">${crm.esc(text)}</a>`;
    const initials = n => (n || '?').split(' ').filter(Boolean).slice(0, 2).map(s => s[0].toUpperCase()).join('');

    /** Add / edit employee opens the entry page. */
    const openEmployeeForm = id => crm.go(id ? '/Employee/Entry/' + id : '/Employee/Entry');

    // =====================================================================
    // Employee entry page  (Views/Employee/Entry)
    // =====================================================================
    function dolToggle() {
        const st = $('#frmEmployee [name=Status]').val();
        const leaving = st === 'Resigned' || st === 'Terminated';
        $('#frmEmployee .emp-dol label').toggleClass('req', leaving);
        $('#frmEmployee [name=DateOfLeaving]').prop('required', leaving);
    }

    function initEmployeeForm(id) {
        const $f = $('#frmEmployee');
        $f[0].reset();
        const photo = crm.photoField($f);
        const $rep = $f.find('[name=ReportingTo]');
        crm.picker($rep, '/Lookup/Employees');
        $f.on('change', '[name=Status]', dolToggle);

        crm.fillLookups($f).then(() => {
            if (!id) { $f.find('[name=DateOfJoining]').val(crm.today()); dolToggle(); return; }
            $.getJSON('/Employee/EmployeeGet', { id }).then(r => {
                if (!r.success) return crm.toast(r.message, false);
                const d = r.data;
                crm.populate($f, d);
                ['DepartmentId', 'DesignationId', 'UnitId', 'ShiftId'].forEach(k => $f.find(`[name=${k}]`).val(d[k] ? String(d[k]) : ''));
                if (d.ReportingTo) crm.setPicked($rep, d.ReportingTo, d.ReportingToName);
                photo.set(d.PhotoUrl);
                dolToggle();
            });
        });

        $f.on('submit', function (e) {
            e.preventDefault();
            const o = crm.formObj($f);
            o.ReportingTo = $rep.val() || 0;
            ['DepartmentId', 'DesignationId', 'UnitId', 'ShiftId'].forEach(k => o[k] = o[k] || 0);
            crm.save($f, '/Employee/EmployeeSave', photo.formData(o), r => {
                if (id) crm.back('/Employee/Details/' + id);
                else location.href = '/Employee/Details/' + r.id;   // new employee -> profile
            }, crm.multipart);
        });
    }

    return { empStatus, empLink, initials, openEmployeeForm, initEmployeeForm };
})(jQuery);
