/* Follow-up client helpers (depends on crm.js) */
window.fu = (function ($) {
    'use strict';
    const esc = s => crm.esc(s);

    const typeIcon = {
        'Call': ['bi-telephone', 'tt-call'], 'WhatsApp': ['bi-whatsapp', 'tt-wa'], 'Meeting': ['bi-people', 'tt-meet'],
        'Visit': ['bi-geo-alt', 'tt-visit'], 'Email': ['bi-envelope', 'tt-follow'], 'SMS': ['bi-chat-dots', 'tt-other']
    };
    const type = t => { const x = typeIcon[t] || typeIcon.SMS; return `<span class="task-type"><i class="bi ${x[0]} ${x[1]}"></i>${esc(t)}</span>`; };
    /** Status badge; pending follow-ups past their time also get an Overdue badge. */
    const status = (s, overdue) => crm.status(s) + (overdue ? ' ' + crm.status('Overdue') : '');
    const good = ['Interested', 'Converted', 'Documents Pending'], bad = ['Not Interested', 'Wrong Number'];
    const outcome = o => o ? `<span class="fu-out ${good.includes(o) ? 'ok' : bad.includes(o) ? 'bad' : 'mid'}">${esc(o)}</span>` : '';
    const when = (d, overdue) => `<span class="text-nowrap ${overdue ? 'due-late' : ''}">${overdue ? '<i class="bi bi-alarm"></i> ' : ''}${esc(d)}</span>`;
    const leadPage = (id, text) => `<a href="/Followup/Lead/${id}" class="fw-semibold">${esc(text)}</a>`;

    /** Schedule a follow-up (entry page). */
    const schedule = leadId => crm.go('/Followup/Entry' + (leadId ? '?leadId=' + leadId : ''));
    const reschedule = id => crm.go('/Followup/Entry/' + id);
    const complete = id => crm.go('/Followup/Complete/' + id);
    const del = id => crm.confirmPost('Delete this follow-up?', '/Followup/FollowupDelete', { id });

    /** Follow-up history of one lead as cards. Resolves with the rows. */
    function timeline(sel, leadId, opts) {
        opts = opts || {};
        return $.post('/Followup/FollowupGetData', { leadId, view: 'all', length: -1, draw: 1, start: 0 }).then(r => {
            const rows = r.data || [];
            $(sel).html(rows.length ? rows.map(f => {
                const pending = f.Status === 'Pending';
                const ic = typeIcon[f.FollowUpType] || typeIcon.SMS;
                return `<div class="fu-item ${pending ? 'pending' : ''} ${f.IsOverdue ? 'late' : ''}">
                    <span class="fu-ic ${ic[1]}"><i class="bi ${ic[0]}"></i></span>
                    <div class="flex-grow-1 min-w-0">
                        <div class="d-flex justify-content-between flex-wrap gap-1">
                            <span><b>${esc(f.FollowUpType)}</b> · ${when(f.FollowUpDate, f.IsOverdue)}</span>
                            <span>${status(f.Status, f.IsOverdue)} ${outcome(f.Outcome)}</span>
                        </div>
                        <div class="small text-muted">${f.EmployeeName ? '<i class="bi bi-person"></i> ' + esc(f.EmployeeName) : 'Not assigned'}${f.CreatedByName ? ' · scheduled by ' + esc(f.CreatedByName) : ''}</div>
                        ${f.Purpose ? `<div class="small mt-1"><i class="bi bi-flag text-muted"></i> ${esc(f.Purpose)}</div>` : ''}
                        ${f.Remarks ? `<div class="fu-rem">${esc(f.Remarks)}</div>` : ''}
                        ${!pending && f.DoneOn ? `<div class="small text-muted mt-1">${f.Status === 'Done' ? 'Done' : 'Cancelled'} ${esc(f.DoneOn)}${f.DoneByName ? ' by ' + esc(f.DoneByName) : ''}</div>` : ''}
                        ${pending && opts.actions !== false ? `<div class="d-flex gap-2 mt-2 flex-wrap">
                            <button class="btn btn-sm btn-crm" onclick="fu.complete(${f.FollowUpId})"><i class="bi bi-check2-circle"></i> Record result</button>
                            <button class="btn btn-sm btn-ghost" onclick="fu.reschedule(${f.FollowUpId})"><i class="bi bi-calendar-event"></i> Reschedule</button>
                            <button class="btn btn-sm btn-ghost text-danger" onclick="fu.del(${f.FollowUpId}).then(()=>location.reload())" title="Delete"><i class="bi bi-trash"></i></button>
                        </div>` : ''}
                    </div>
                </div>`;
            }).join('') : `<div class="empty"><i class="bi bi-arrow-repeat"></i>No follow-ups yet${opts.actions !== false ? `<div class="mt-2"><button class="btn btn-sm btn-crm" onclick="fu.schedule(${leadId})"><i class="bi bi-plus-lg"></i> Schedule follow-up</button></div>` : ''}</div>`);
            return rows;
        });
    }

    const pad = n => String(n).padStart(2, '0');
    const isoLocal = d => `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}T${pad(d.getHours())}:${pad(d.getMinutes())}`;
    /** Quick date buttons: [data-days] (0 = today) with [data-hour]; [data-hours] = from now. */
    function quickDates($box, $input) {
        $box.on('click', 'button', function () {
            const d = new Date();
            if ($(this).data('hours') != null) { d.setHours(d.getHours() + Number($(this).data('hours')), 0, 0, 0); }
            else { d.setDate(d.getDate() + Number($(this).data('days'))); d.setHours(Number($(this).data('hour') || 11), 0, 0, 0); }
            $input.val(isoLocal(d));
        });
    }

    return { type, status, outcome, when, leadPage, schedule, reschedule, complete, del, timeline, quickDates, isoLocal };
})(jQuery);
