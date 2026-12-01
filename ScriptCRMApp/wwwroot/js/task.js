/* Task management client helpers (depends on crm.js) */
window.task = (function ($) {
    'use strict';
    const esc = s => crm.esc(s);

    const typeIcon = {
        'Client Visit': ['bi-geo-alt', 'tt-visit'], 'Lead Follow-up': ['bi-arrow-repeat', 'tt-follow'], 'Call': ['bi-telephone', 'tt-call'],
        'Meeting': ['bi-people', 'tt-meet'], 'Document Collection': ['bi-folder2-open', 'tt-doc'], 'Other': ['bi-check2-square', 'tt-other']
    };
    const type = t => { const x = typeIcon[t] || typeIcon.Other; return `<span class="task-type"><i class="bi ${x[0]} ${x[1]}"></i>${esc(t)}</span>`; };
    const pri = p => `<span class="text-nowrap"><i class="bi bi-flag-fill pri-${esc(p)}"></i> ${esc(p)}</span>`;
    /** Status badge; open tasks past their due time also get an Overdue badge. */
    const status = (s, overdue) => crm.status(s) + (overdue ? ' ' + crm.status('Overdue') : '');
    const due = (d, overdue) => `<span class="text-nowrap ${overdue ? 'due-late' : ''}">${overdue ? '<i class="bi bi-alarm"></i> ' : ''}${esc(d)}</span>`;
    const link = (id, text) => `<a href="/Task/Detail/${id}" class="fw-semibold">${esc(text)}</a>`;

    /** Assign a task (entry page). o: { leadId, employeeId, type } */
    function assign(o) {
        o = o || {};
        const q = [];
        if (o.leadId) q.push('leadId=' + o.leadId);
        if (o.employeeId) q.push('employeeId=' + o.employeeId);
        if (o.type) q.push('type=' + encodeURIComponent(o.type));
        crm.go('/Task/Entry' + (q.length ? '?' + q.join('&') : ''));
    }

    /** Compact task table (lead record / employee profile). filter: { leadId } or { employeeId } */
    function miniTable(sel, filter, hideCol) {
        return $.post('/Task/TaskGetData', Object.assign({ view: 'all', length: -1, draw: 1, start: 0 }, filter)).then(r => {
            const rows = r.data || [];
            $(sel).html(rows.length ? `<thead><tr><th>Task</th><th>Type</th>${hideCol === 'employee' ? '' : '<th>Assigned to</th>'}${hideCol === 'lead' ? '' : '<th>Lead</th>'}<th>Due</th><th>Status</th></tr></thead><tbody>${rows.map(t => `
                <tr><td>${link(t.TaskId, t.Title)}<div class="small text-muted">${esc(t.TaskNo)}</div></td>
                    <td>${type(t.TaskType)}</td>
                    ${hideCol === 'employee' ? '' : `<td>${esc(t.EmployeeName)}</td>`}
                    ${hideCol === 'lead' ? '' : `<td>${t.LeadId ? crm.leadLink(t.LeadId, t.LeadText) : '<span class="text-muted">—</span>'}</td>`}
                    <td class="small">${due(t.DueDate, t.IsOverdue)}</td>
                    <td>${status(t.Status, t.IsOverdue)}${t.VisitOutcome ? `<div class="small text-muted">${esc(t.VisitOutcome)}</div>` : ''}</td></tr>`).join('')}</tbody>`
                : '<tbody><tr><td class="empty"><i class="bi bi-list-check"></i>No tasks yet</td></tr></tbody>');
            return rows;
        });
    }

    return { type, pri, status, due, link, assign, miniTable };
})(jQuery);
