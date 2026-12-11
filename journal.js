(function () {
  "use strict";

  function create() {
    return { entries: [], active: null, pendingStart: null, notes: {} };
  }

  function start(state, title, now = Date.now(), firstStart = now) {
    if (state.active) {
      throw new Error("请先结束正在记录的事项。");
    }
    if (typeof title !== "string" || !title.trim()) {
      throw new Error("请输入事项名称。");
    }
    const startedAt = state.pendingStart ?? firstStart;
    if (!Number.isFinite(startedAt) || (state.pendingStart === null && startedAt > now)) {
      throw new Error("请输入有效的开始时间，且不能晚于当前时间。");
    }

    return {
      ...state,
      active: { id: state.entries.length + 1, title: title.trim(), start: startedAt },
      pendingStart: null,
    };
  }

  function stop(state, now = Date.now()) {
    if (!state.active) {
      throw new Error("当前没有正在记录的事项。");
    }
    const end = Math.max(state.active.start, now);
    return {
      ...state,
      entries: [...state.entries, { ...state.active, end }],
      active: null,
      pendingStart: end,
    };
  }

  function dateKey(timestamp = Date.now()) {
    const date = new Date(timestamp);
    const year = String(date.getFullYear()).padStart(4, "0");
    const month = String(date.getMonth() + 1).padStart(2, "0");
    const day = String(date.getDate()).padStart(2, "0");
    return `${year}-${month}-${day}`;
  }

  function dayBounds(key) {
    const midnight = new Date(`${key}T00:00:00`);
    if (!/^\d{4}-\d{2}-\d{2}$/.test(key) || dateKey(midnight) !== key) {
      throw new Error("请输入有效的日期。");
    }
    const dayStart = midnight.getTime();
    midnight.setDate(midnight.getDate() + 1);
    midnight.setHours(0, 0, 0, 0);
    return [dayStart, midnight.getTime()];
  }

  function clipToDay(entry, dayStart, dayEnd, now) {
    const ongoing = entry.end === undefined;
    const actualEnd = entry.end ?? Math.max(entry.start, now);
    if (entry.start >= dayEnd || actualEnd < dayStart) return null;
    if (!ongoing && actualEnd === dayStart && entry.start < dayStart) return null;

    const start = Math.max(entry.start, dayStart);
    const end = Math.min(actualEnd, dayEnd);
    return {
      id: entry.id,
      title: entry.title,
      start,
      end,
      active: ongoing && actualEnd < dayEnd,
      duration: end - start,
      continuesFromPreviousDay: entry.start < dayStart,
      continuesIntoNextDay: actualEnd > dayEnd || (ongoing && actualEnd === dayEnd),
    };
  }

  function timeline(state, key, now = Date.now()) {
    const [dayStart, dayEnd] = dayBounds(key);
    const rows = [];
    for (const entry of state.entries) {
      const row = clipToDay(entry, dayStart, dayEnd, now);
      if (row) rows.push(row);
    }
    if (state.active) {
      const row = clipToDay(state.active, dayStart, dayEnd, now);
      if (row) rows.push(row);
    }
    return rows;
  }

  function note(state, key) {
    return Object.hasOwn(state.notes, key) ? state.notes[key] : "";
  }

  function setNote(state, key, content) {
    dayBounds(key);
    const notes = { ...state.notes };
    if (content) {
      notes[key] = content;
    } else {
      delete notes[key];
    }
    return { ...state, notes };
  }

  const Journal = { create, start, stop, dateKey, timeline, note, setNote };
  if (typeof module !== "undefined" && module.exports) {
    module.exports = Journal;
  } else {
    globalThis.Journal = Journal;
  }
})();
