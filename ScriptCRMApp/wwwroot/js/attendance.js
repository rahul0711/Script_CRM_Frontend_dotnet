/* Attendance client helpers (depends on crm.js) */
window.att = (function ($) {
    'use strict';
    const esc = s => crm.esc(s);

    /** Status code → colour tone (same palette as the counters). */
    const TONE = { P: 't-green', AB: 't-red', WO: 't-grey', WOP: 't-sky', PH: 't-purple', HD: 't-amber', MP: 't-teal', IN: 't-indigo', OT: 't-indigo', Late: 't-amber', '-': '' };
    const NAME = { P: 'Present', AB: 'Absent', WO: 'Weekly off', WOP: 'Worked on off / holiday', PH: 'Public holiday', HD: 'Half day', MP: 'Miss punch', IN: 'In (on duty)', OT: 'Overtime days', Late: 'Late days', '-': 'Not on rolls' };

    const badge = (code, tip) => code ? `<span class="att-code ${TONE[code] || ''}" title="${esc(tip || NAME[code] || code)}">${esc(code)}</span>` : '';
    const hm = m => m > 0 ? `${Math.floor(m / 60)}:${String(m % 60).padStart(2, '0')}` : '';

    /** Coloured counters like: [4 P] [22 AB] [3 WO] … keys: list of codes; totals: {code: n} */
    const counters = (keys, totals) => `<div class="att-counters">${keys.map(k =>
        `<div class="att-counter ${TONE[k] || 't-slate'}" title="${esc(NAME[k] || k)}"><div class="v">${Number(totals[k] || 0).toLocaleString('en-IN', { maximumFractionDigits: 1 })}</div><div class="l">${esc(k)}</div></div>`).join('')}</div>`;

    /** Common filter bar: employee picker + department dropdown. */
    function filterBar(o) {
        const $emp = $(o.emp), $dept = $(o.dept);
        crm.picker($emp, '/Lookup/Employees', null, { all: true });
        if ($dept.length) crm.fill($dept, '/Lookup/Departments', 'All departments');
        return () => ({ employeeId: $emp.val() || 0, departmentId: $dept.val() || 0 });
    }

    const pad = n => String(n).padStart(2, '0');
    const iso = d => `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`;
    const daysAgo = n => { const d = new Date(); d.setDate(d.getDate() - n); return iso(d); };
    const monthStart = () => { const d = new Date(); return iso(new Date(d.getFullYear(), d.getMonth(), 1)); };

    return { TONE, NAME, badge, hm, counters, filterBar, iso, daysAgo, monthStart, today: () => iso(new Date()) };
})(jQuery);
