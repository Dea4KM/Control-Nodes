(() => {
  "use strict";

  const registry = Array.isArray(window.PROTOTYPE_REGISTRY) ? window.PROTOTYPE_REGISTRY : [];
  const byId = new Map(registry.map(item => [item.id, item]));
  const $ = id => document.getElementById(id);
  const elements = {
    list: $("prototype-list"),
    search: $("prototype-search"),
    count: $("experiment-count"),
    frame: $("prototype-frame"),
    stageFrame: $("stage-frame"),
    title: $("stage-title"),
    category: $("stage-category"),
    frameStatus: $("frame-status"),
    dimensions: $("stage-dimensions"),
    aspect: $("aspect-select"),
    guides: $("guides-button"),
    guideOverlay: $("guide-overlay"),
    reload: $("reload-button"),
    open: $("open-button"),
    fullscreen: $("fullscreen-button"),
    empty: $("empty-stage"),
    inspectorTitle: $("inspector-title"),
    description: $("inspector-description"),
    state: $("experiment-state"),
    tags: $("tag-list"),
    objective: $("objective-text"),
    approvalDescription: $("approval-description"),
    approvalButton: $("approval-button"),
    observationForm: $("observation-form"),
    observationInput: $("observation-input"),
    notes: $("notes-list"),
    noteCount: $("note-count"),
    export: $("export-button")
  };

  let selectedId = null;
  let loadedId = null;
  let observations = [];
  let approvals = {};
  let storageAvailable = true;

  function readStorage(key, fallback) {
    try {
      const raw = localStorage.getItem(key);
      return raw ? JSON.parse(raw) : fallback;
    } catch {
      storageAvailable = false;
      return fallback;
    }
  }

  function writeStorage(key, value) {
    try {
      localStorage.setItem(key, JSON.stringify(value));
    } catch {
      storageAvailable = false;
    }
  }

  approvals = readStorage("cn-baseplate-approvals-v1", {});
  if (!approvals || typeof approvals !== "object") approvals = {};

  function getNoteKey(id) {
    return "cn-baseplate-notes-v1:" + id;
  }

  function setFrameStatus(value) {
    elements.frameStatus.textContent = value;
  }

  function formatTime(iso) {
    const date = new Date(iso);
    if (Number.isNaN(date.getTime())) return "";
    return date.toLocaleString(undefined, {
      month: "short", day: "2-digit", hour: "2-digit", minute: "2-digit"
    });
  }

  function renderList(filter = "") {
    const query = filter.trim().toLowerCase();
    const matches = registry.filter(item =>
      (item.title + " " + item.category + " " + item.tags.join(" ")).toLowerCase().includes(query)
    );
    elements.list.replaceChildren();
    elements.count.textContent = String(registry.length).padStart(2, "0");

    if (!matches.length) {
      const empty = document.createElement("div");
      empty.className = "library-empty";
      empty.textContent = "No experiments match this search.";
      elements.list.append(empty);
      return;
    }

    matches.forEach(item => {
      const button = document.createElement("button");
      button.type = "button";
      button.className = "prototype-item";
      button.setAttribute("aria-current", String(item.id === selectedId));
      const top = document.createElement("div");
      top.className = "prototype-item-top";
      const title = document.createElement("span");
      title.className = "prototype-item-title";
      title.textContent = item.title;
      const number = document.createElement("span");
      number.className = "prototype-item-number";
      number.textContent = String(registry.indexOf(item) + 1).padStart(2, "0");
      top.append(title, number);

      const meta = document.createElement("div");
      meta.className = "prototype-item-meta";
      const category = document.createElement("span");
      category.textContent = item.category;
      const status = document.createElement("span");
      const approved = approvals[item.id] === true;
      status.className = "item-status" + (approved ? " approved" : "");
      status.textContent = approved ? "APPROVED" : item.status;
      meta.append(category, status);
      button.append(top, meta);
      button.addEventListener("click", () => selectPrototype(item.id));
      elements.list.append(button);
    });
  }

  function renderNotes() {
    elements.notes.replaceChildren();
    elements.noteCount.textContent = observations.length + (observations.length === 1 ? " NOTE" : " NOTES");

    if (!observations.length) {
      const empty = document.createElement("div");
      empty.className = "notes-empty";
      empty.textContent = "No observations yet. Notes are saved locally for each experiment.";
      elements.notes.append(empty);
      return;
    }

    observations.slice().reverse().forEach(note => {
      const row = document.createElement("div");
      row.className = "note-entry";
      const time = document.createElement("span");
      time.className = "note-time";
      time.textContent = formatTime(note.createdAt);
      const content = document.createElement("span");
      content.className = "note-text";
      content.textContent = note.text;
      row.append(time, content);
      elements.notes.append(row);
    });
  }

  function renderApproval() {
    const approved = selectedId && approvals[selectedId] === true;
    elements.state.textContent = selectedId ? (approved ? "APPROVED FOR ASSEMBLY" : "IN TEST") : "NO SELECTION";
    elements.state.classList.toggle("approved", Boolean(approved));
    elements.approvalButton.disabled = !selectedId;
    elements.approvalButton.classList.toggle("is-approved", Boolean(approved));
    elements.approvalButton.innerHTML = approved
      ? 'RETURN TO TESTING <span>↶</span>'
      : 'APPROVE FOR ASSEMBLY <span>→</span>';
    elements.approvalDescription.textContent = approved
      ? "Approved locally for the future integrated prototype. No code has been merged."
      : "Approval is a local planning marker. It does not merge code or modify the application.";
  }

  function selectPrototype(id) {
    const item = byId.get(id);
    if (!item) return;

    selectedId = id;
    loadedId = id;
    observations = readStorage(getNoteKey(id), []);
    if (!Array.isArray(observations)) observations = [];

    elements.title.textContent = item.title;
    elements.category.textContent = item.category;
    elements.inspectorTitle.textContent = item.title;
    elements.description.textContent = item.description;
    elements.objective.textContent = item.objective;

    elements.tags.replaceChildren();
    item.tags.forEach(value => {
      const tag = document.createElement("span");
      tag.className = "tag";
      tag.textContent = value;
      elements.tags.append(tag);
    });

    elements.empty.hidden = true;
    elements.frame.classList.add("is-visible");
    elements.frame.src = item.src;
    setFrameStatus("LOADING EXPERIMENT");
    renderNotes();
    renderApproval();
    renderList(elements.search.value);
  }

  function currentItem() {
    return selectedId ? byId.get(selectedId) : null;
  }

  elements.frame.addEventListener("load", () => {
    if (loadedId) setFrameStatus("EXPERIMENT LOADED");
  });
  elements.frame.addEventListener("error", () => setFrameStatus("LOAD ERROR — CHECK PROTOTYPE PATH"));

  elements.search.addEventListener("input", () => renderList(elements.search.value));

  elements.aspect.addEventListener("change", () => {
    const value = elements.aspect.value;
    elements.stageFrame.dataset.aspect = value;
    elements.dimensions.textContent = value === "free" ? "RESPONSIVE FRAME" : value + " FRAME";
  });

  elements.guides.addEventListener("click", () => {
    const visible = elements.guides.getAttribute("aria-pressed") !== "true";
    elements.guides.setAttribute("aria-pressed", String(visible));
    elements.guideOverlay.classList.toggle("visible", visible);
  });

  elements.reload.addEventListener("click", () => {
    const item = currentItem();
    if (!item) return;
    loadedId = item.id;
    setFrameStatus("RELOADING EXPERIMENT");
    elements.frame.src = item.src;
  });

  elements.open.addEventListener("click", () => {
    const item = currentItem();
    if (item) window.open(item.src, "_blank", "noopener,noreferrer");
  });

  elements.fullscreen.addEventListener("click", async () => {
    try {
      if (!document.fullscreenElement) await elements.stageFrame.requestFullscreen();
      else await document.exitFullscreen();
    } catch {
      setFrameStatus("FULLSCREEN NOT AVAILABLE");
    }
  });

  document.addEventListener("fullscreenchange", () => {
    elements.fullscreen.textContent = document.fullscreenElement ? "EXIT FULLSCREEN" : "FULLSCREEN";
  });

  elements.approvalButton.addEventListener("click", () => {
    if (!selectedId) return;
    approvals[selectedId] = approvals[selectedId] !== true;
    writeStorage("cn-baseplate-approvals-v1", approvals);
    renderApproval();
    renderList(elements.search.value);
  });

  elements.observationForm.addEventListener("submit", event => {
    event.preventDefault();
    const item = currentItem();
    const text = elements.observationInput.value.trim();
    if (!item || !text) return;

    observations.push({ createdAt: new Date().toISOString(), text });
    writeStorage(getNoteKey(item.id), observations);
    elements.observationInput.value = "";
    renderNotes();
  });

  elements.export.addEventListener("click", () => {
    const item = currentItem();
    if (!item) {
      setFrameStatus("SELECT AN EXPERIMENT TO EXPORT NOTES");
      return;
    }

    const lines = [
      "# " + item.title + " — Test Notes",
      "",
      "- Category: " + item.category,
      "- Status: " + (approvals[item.id] ? "Approved for assembly" : "In test"),
      "- Exported: " + new Date().toLocaleString(),
      "",
      "## Objective",
      item.objective,
      "",
      "## Observations",
      ...(observations.length
        ? observations.map(note => "- [" + formatTime(note.createdAt) + "] " + note.text)
        : ["- No observations recorded."]),
      ""
    ];

    const blob = new Blob([lines.join("\n")], { type: "text/markdown;charset=utf-8" });
    const url = URL.createObjectURL(blob);
    const anchor = document.createElement("a");
    anchor.href = url;
    anchor.download = item.id + "-test-notes.md";
    anchor.click();
    setTimeout(() => URL.revokeObjectURL(url), 1000);
  });

  renderList();
  elements.dimensions.textContent = elements.aspect.value + " FRAME";
  if (registry.length > 0) selectPrototype(registry[0].id);
})();
