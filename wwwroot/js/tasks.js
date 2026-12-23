// Shared to-do list ("Việc nhà"). The server renders the list and the form; this file sends the changes.
var taskFormKey = '';
var taskFilter = '';

function loadTasks() {
    $.get('/Task/Index', function (data) {
        if (data) {
            //the modal lives in the tab, so its backdrop has to go with it.
            hideTaskForm();
            $("#tasks-tab-pane").html(data);
            showBudgetTimes("#taskPage", { day: '2-digit', month: '2-digit', hour: '2-digit', minute: '2-digit' });
            applyTaskFilter();
        }
    }).fail(function () {
        errorToast(genericErrorMessage());
    });
}
function filterTasks(button) {
    taskFilter = String($(button).data('task-filter'));
    applyTaskFilter();
}
function applyTaskFilter() {
    //a person who is no longer listed must not leave an empty page behind.
    if (!$(`[data-task-filter="${taskFilter}"]`).length) {
        taskFilter = '';
    }
    $('[data-task-filter]').each(function () {
        var active = String($(this).data('task-filter')) == taskFilter;
        $(this).toggleClass('active', active).attr('aria-pressed', active ? 'true' : 'false');
    });
    $('.task-item').each(function () {
        var assignee = String($(this).data('assignee'));
        $(this).toggleClass('d-none', taskFilter != '' && assignee != '0' && assignee != taskFilter);
    });
    $('.task-group').each(function () {
        var count = $(this).find('.task-item:not(.d-none)').length;
        $(this).toggleClass('d-none', count == 0).find('.task-count').text(count);
    });
}
function postTask(action, body, done, failed) {
    $.ajax({
        url: `/Task/${action}`,
        type: 'POST',
        contentType: 'application/json',
        data: JSON.stringify(body),
        success: function (result) {
            if (result.success) {
                successToast(result.message);
                if (done) { done(); }
            } else {
                errorToast(result.message || genericErrorMessage());
                if (failed) { failed(); }
            }
        },
        error: function () {
            errorToast(genericErrorMessage());
            if (failed) { failed(); }
        }
    });
}
function taskAction(action, id, occurrence) {
    postTask(action, { id: id, occurrence: occurrence }, loadTasks, loadTasks);
}
function completeTask(id, occurrence) {
    taskAction('Complete', id, occurrence);
}
function showTaskForm(id) {
    $.get(`/Task/Form?id=${encodeURIComponent(id)}`, function (data) {
        taskFormKey = newTaskKey();
        $("#taskModalContent").html(data);
        updateTaskForm();
        bootstrap.Modal.getOrCreateInstance($("#taskModal")[0]).show();
    }).fail(function () {
        errorToast(genericErrorMessage());
        loadTasks();
    });
}
function newTaskKey() {
    //randomUUID needs HTTPS; the app is also opened over plain HTTP inside the home network.
    var bytes = crypto.getRandomValues(new Uint8Array(16));
    return Array.from(bytes, function (x) { return x.toString(16).padStart(2, '0'); }).join('');
}
function hideTaskForm() {
    var element = $("#taskModal")[0];
    var modal = element ? bootstrap.Modal.getInstance(element) : null;
    if (modal) {
        modal.dispose();
        $('.modal-backdrop').remove();
        $('body').removeClass('modal-open').css({ overflow: '', paddingRight: '' });
    }
}
function updateTaskForm() {
    var hasDate = $("#taskDueDate").val() != '';
    var repeat = $("#taskRepeat").val();
    $(".task-needs-date").toggleClass('d-none', !hasDate);
    $("#taskDueTime").prop('disabled', !hasDate);
    $("#taskNoTimeHint").toggleClass('d-none', $("#taskDueTime").val() != '');
    $(".task-repeat").toggleClass('d-none', !repeat);
    $("#taskDays").toggleClass('d-none', repeat != 'WEEKLY' || $("#taskFromCompletion").is(':checked'));
}
function collectTaskRepeat() {
    var frequency = $("#taskRepeat").val();
    var due = $("#taskDueDate").val();
    if (!frequency || !due) {
        return '';
    }
    var parts = [`FREQ=${frequency}`, `INTERVAL=${parseInt($("#taskInterval").val(), 10) || 1}`];
    var days = $("#taskDays input:checked").map(function () { return this.value; }).get();
    if (frequency == 'WEEKLY' && days.length && !$("#taskFromCompletion").is(':checked')) {
        parts.push(`BYDAY=${days.join(',')}`);
    }
    if (frequency == 'MONTHLY') {
        //in a short month the due date is earlier than the day of the rule: keep the rule unless the date was changed.
        var kept = parseInt($("#taskForm").data('month-day'), 10);
        var day = kept && due == $("#taskForm").attr('data-due') ? kept : parseInt(due.slice(8), 10);
        parts.push(day == 31 ? 'BYMONTHDAY=-1' : day == 30 ? 'BYMONTHDAY=28,29,30;BYSETPOS=-1' : `BYMONTHDAY=${day}`);
    }
    var until = $("#taskUntil").val();
    if (until) {
        parts.push(`UNTIL=${until.replaceAll('-', '')}`);
    }
    return parts.join(';');
}
function saveTask() {
    var form = $("#taskForm");
    var hasDate = $("#taskDueDate").val() != '';
    $("#taskSaveButton").prop('disabled', true);
    postTask('Save', {
        id: parseInt(form.data('id'), 10),
        version: parseInt(form.data('version'), 10),
        key: taskFormKey,
        task: {
            title: $("#taskTitle").val(),
            notes: $("#taskNotes").val(),
            assigneeId: parseInt($("#taskAssignee").val(), 10),
            dueDate: $("#taskDueDate").val(),
            dueTime: hasDate ? $("#taskDueTime").val() : '',
            important: $("#taskImportant").is(':checked'),
            reminderMinutes: hasDate ? $('input[name="taskReminder"]:checked').map(function () { return parseInt(this.value, 10); }).get() : [],
            repeat: collectTaskRepeat(),
            repeatFromCompletion: $("#taskFromCompletion").is(':checked'),
            hideFromHomeAssistant: $("#taskHideFromHa").is(':checked')
        }
    }, loadTasks, function () {
        $("#taskSaveButton").prop('disabled', false);
    });
}
function deleteTask() {
    taskAction('Delete', parseInt($("#taskForm").data('id'), 10), '');
}
function saveTaskSettings() {
    postTask('Settings', { reminderChannel: $("#taskReminderChannel").val() });
}

// "Việc cần làm" widget on the overview.
function loadOverviewTasks() {
    var holder = $("#overviewTasks");
    if (!holder.length) { return; }
    $.get('/Task/Widget', function (data) {
        holder.html(data);
    });
}
function completeOverviewTask(id, occurrence) {
    postTask('Complete', { id: id, occurrence: occurrence }, loadOverviewTasks, loadOverviewTasks);
}
function openTasksTab() {
    $("#tasks-tab").first().tab('show');
}
