(() => {
  'use strict';

  const storageKey = 'day-clock.journal.v1';
  const byId = (id) => document.getElementById(id);
  const nameInput = byId('activity-name');
  const firstStartInput = byId('activity-start');
  const firstStartDetails = byId('initial-time');
  const submitButton = byId('activity-submit');
  const errorMessage = byId('activity-error');
  const dateInput = byId('journal-date');
  const nextDay = byId('next-day');
  const todayButton = byId('today-button');
  const notesInput = byId('day-notes');
  const timelineList = byId('timeline-list');
  const weekday = new Intl.DateTimeFormat('zh-CN', { weekday: 'long' });
  const fullDate = new Intl.DateTimeFormat('zh-CN', {
    year: 'numeric', month: 'long', day: 'numeric', weekday: 'long',
  });
  const shortDate = new Intl.DateTimeFormat('zh-CN', { month: 'long', day: 'numeric' });
  let storageStatus = 'ready';
  let state = readState();
  let today = Journal.dateKey();
  let selectedDay = today;
  let liveRow = null;

  function readState() {
    try {
      const stored = localStorage.getItem(storageKey);
      return stored === null ? Journal.create() : decodeState(stored);
    } catch {
      storageStatus = 'unavailable';
      return Journal.create();
    }
  }

  function decodeState(stored) {
    const saved = JSON.parse(stored);
    if (!saved || !Array.isArray(saved.entries) || !saved.notes || typeof saved.notes !== 'object') {
      throw new Error('无法读取本地记录。');
    }
    return saved;
  }

  function saveState(next) {
    state = next;
    if (storageStatus !== 'unavailable') {
      try {
        localStorage.setItem(storageKey, JSON.stringify(state));
        storageStatus = 'ready';
      } catch {
        storageStatus = 'unsaved';
      }
    }
    renderStorage();
  }

  function renderStorage() {
    byId('storage-status').textContent = storageStatus === 'ready'
      ? '事项和记事保存在当前浏览器中'
      : '浏览器未能保存记录，请保持此页面打开';
    byId('note-state').textContent = storageStatus === 'ready' ? '自动保存' : '暂未保存';
  }

  function pad(number) {
    return String(number).padStart(2, '0');
  }

  function formatTime(timestamp, withSeconds = false) {
    const date = new Date(timestamp);
    const minutes = `${pad(date.getHours())}:${pad(date.getMinutes())}`;
    return withSeconds ? `${minutes}:${pad(date.getSeconds())}` : minutes;
  }

  function formatMoment(timestamp) {
    const time = formatTime(timestamp, true);
    return Journal.dateKey(timestamp) === today ? time : `${shortDate.format(timestamp)} ${time}`;
  }

  function durationParts(milliseconds) {
    const seconds = Math.max(0, Math.floor(milliseconds / 1000));
    return [Math.floor(seconds / 3600), Math.floor(seconds / 60) % 60, seconds % 60];
  }

  function formatDuration(milliseconds) {
    const [hours, minutes, seconds] = durationParts(milliseconds);
    if (hours) return minutes ? `${hours} 小时 ${minutes} 分钟` : `${hours} 小时`;
    if (minutes) return `${minutes} 分钟`;
    return `${seconds} 秒`;
  }

  function displayDate(day) {
    return new Date(`${day}T12:00:00`);
  }

  function moveDay(by) {
    const date = displayDate(selectedDay);
    date.setDate(date.getDate() + by);
    selectDay(Journal.dateKey(date.getTime()));
  }

  function selectDay(day) {
    if (!day || day > today) {
      dateInput.value = selectedDay;
      return;
    }
    selectedDay = day;
    renderJournal();
  }

  function showError(message = '') {
    errorMessage.textContent = message;
    errorMessage.hidden = !message;
  }

  function renderActivity() {
    const { active, pendingStart } = state;
    const mode = active ? 'active' : pendingStart !== null ? 'pending' : 'idle';
    const activityHint = byId('activity-hint');
    const detail = byId('activity-detail');

    byId('activity-state').dataset.state = mode;
    byId('activity-status').textContent = { active: '进行中', pending: '等待命名', idle: '等待开始' }[mode];
    byId('activity-title').textContent = active?.title ?? (mode === 'pending' ? '接下来做什么？' : '开始记录第一件事');
    byId('activity-duration').hidden = !active;
    detail.hidden = !active;
    detail.textContent = active ? `开始于 ${formatMoment(active.start)}` : '';
    byId('activity-input').hidden = Boolean(active);
    nameInput.disabled = Boolean(active);
    firstStartDetails.hidden = mode !== 'idle';
    firstStartInput.disabled = mode !== 'idle';
    byId('action-label').textContent = active ? '结束事项' : '开始事项';
    byId('action-icon').setAttribute('d', active ? 'M6 6h12v12H6z' : 'M8 5v14l11-7z');
    activityHint.hidden = mode === 'idle';
    activityHint.textContent = mode === 'pending'
      ? `下一件事从 ${formatMoment(pendingStart)} 开始。`
      : '结束时会记下下一件事的开始时间。';
  }

  function makeTimelineRow(row) {
    const item = document.createElement('li');
    item.className = 'timeline-event';
    if (row.active) item.dataset.state = 'active';

    const marker = document.createElement('span');
    marker.className = 'event-marker';
    marker.setAttribute('aria-hidden', 'true');

    const body = document.createElement('div');
    body.className = 'event-body';
    const heading = document.createElement('div');
    heading.className = 'event-top';
    const title = document.createElement('h3');
    title.textContent = row.title;
    const duration = document.createElement('span');
    duration.className = 'event-duration';
    duration.textContent = formatDuration(row.duration);
    heading.append(title, duration);

    const time = document.createElement('p');
    time.className = 'event-time';
    const startLabel = row.continuesFromPreviousDay ? '00:00' : formatTime(row.start, true);
    const endsAtMidnight = Journal.dateKey(row.end) !== selectedDay;
    let endLabel = endsAtMidnight ? '24:00' : formatTime(row.end, true);
    if (row.active) endLabel = '进行中';
    time.textContent = `${startLabel} – ${endLabel}`;

    if (row.active) liveRow = { start: row.start, element: duration };
    body.append(heading, time);
    item.append(marker, body);
    return item;
  }

  function renderNoteCount() {
    byId('note-count').textContent = `${Array.from(notesInput.value).length} 字`;
  }

  function renderJournal(now = Date.now()) {
    if (dateInput.value !== selectedDay) dateInput.value = selectedDay;
    dateInput.max = today;
    nextDay.disabled = selectedDay === today;
    todayButton.disabled = selectedDay === today;

    const rows = Journal.timeline(state, selectedDay, now);
    liveRow = null;
    timelineList.replaceChildren(...rows.map(makeTimelineRow));
    timelineList.hidden = !rows.length;
    byId('empty-timeline').hidden = Boolean(rows.length);
    byId('empty-hint').hidden = selectedDay !== today;
    byId('event-count').textContent = `${rows.length} 项`;

    const note = Journal.note(state, selectedDay);
    if (notesInput.value !== note) notesInput.value = note;
    byId('note-date').textContent = selectedDay === today ? '今天' : shortDate.format(displayDate(selectedDay));
    renderNoteCount();
  }

  function updateClock(now = Date.now()) {
    const date = new Date(now);
    const newDay = Journal.dateKey(now);
    if (newDay !== today) {
      if (selectedDay === today) selectedDay = newDay;
      today = newDay;
      renderActivity();
      renderJournal(now);
    }

    const seconds = date.getSeconds();
    const dialAngle = (date.getHours() + date.getMinutes() / 60 + seconds / 3600) * 15;
    byId('clock-hm').textContent = formatTime(now);
    byId('clock-seconds').textContent = `:${pad(seconds)}`;
    byId('clock-hand').style.setProperty('--dial-angle', `${dialAngle}deg`);

    if (byId('clock-date').dateTime !== today) {
      byId('clock-date').dateTime = today;
      byId('clock-date').textContent = fullDate.format(date);
      byId('header-date').dateTime = today;
      byId('header-date').textContent = weekday.format(date);
    }

    if (state.active) {
      byId('activity-duration').textContent = durationParts(now - state.active.start).map(pad).join(':');
    }
    if (liveRow) liveRow.element.textContent = formatDuration(now - liveRow.start);
  }

  byId('activity-form').addEventListener('submit', (event) => {
    event.preventDefault();
    showError();
    const now = Date.now();
    updateClock(now);
    const ending = Boolean(state.active);
    const firstStart = !firstStartInput.disabled && firstStartInput.value
      ? new Date(firstStartInput.value).getTime()
      : now;

    try {
      const next = ending ? Journal.stop(state, now) : Journal.start(state, nameInput.value, now, firstStart);
      saveState(next);
      firstStartDetails.open = false;
      firstStartInput.value = '';
      nameInput.value = '';
      selectDay(today);
      renderActivity();
      updateClock(now);
      if (ending) nameInput.focus();
      else submitButton.focus();
    } catch (error) {
      showError(error.message);
    }
  });

  nameInput.addEventListener('input', () => showError());
  firstStartInput.addEventListener('input', () => showError());
  byId('previous-day').addEventListener('click', () => moveDay(-1));
  nextDay.addEventListener('click', () => moveDay(1));
  dateInput.addEventListener('change', () => selectDay(dateInput.value));
  todayButton.addEventListener('click', () => selectDay(today));
  notesInput.addEventListener('input', () => {
    saveState(Journal.setNote(state, selectedDay, notesInput.value));
    renderNoteCount();
  });

  window.addEventListener('storage', (event) => {
    if (event.key !== storageKey) return;
    try {
      state = event.newValue === null ? Journal.create() : decodeState(event.newValue);
      storageStatus = 'ready';
      renderActivity();
      renderJournal();
      renderStorage();
      updateClock();
    } catch {
      storageStatus = 'unavailable';
      renderStorage();
    }
  });

  const dialMarks = byId('dial-marks');
  for (let hour = 0; hour < 24; hour += 1) {
    const mark = document.createElement('span');
    mark.className = 'dial-mark';
    mark.style.setProperty('--turn', `${hour * 15}deg`);
    dialMarks.append(mark);
  }

  renderActivity();
  renderJournal();
  renderStorage();
  updateClock();
  window.setInterval(updateClock, 250);
})();
