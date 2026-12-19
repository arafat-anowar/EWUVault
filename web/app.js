/* ==========================================================================
   EWU Vault — Read-Only Public Frontend SPA
   Visitors can browse, search, filter, preview, and download materials only.
   Uploads, edits, and deletes are performed exclusively via EWUVault.exe.
   ========================================================================== */

(function () {
  'use strict';

  const CATEGORIES = [
    'Lecture Slides',
    'Notes',
    'Lab Manual',
    'Assignment',
    'Past Questions',
    'Textbook / PDF',
    'Other'
  ];

  const TERM_ORDER = { Fall: 3, Summer: 2, Spring: 1 };

  const state = {
    vault: {
      version: 1,
      updatedAt: null,
      semesters: [],
      courses: [],
      files: []
    },
    search: '',
    categoryFilter: 'ALL',
    sidebarSemester: 'ALL',
    expandedCourses: new Set(),
    connected: false
  };

  const $ = (id) => document.getElementById(id);

  function esc(str) {
    return String(str == null ? '' : str)
      .replace(/&/g, '&amp;')
      .replace(/</g, '&lt;')
      .replace(/>/g, '&gt;')
      .replace(/"/g, '&quot;')
      .replace(/'/g, '&#39;');
  }

  function formatBytes(bytes) {
    const n = Number(bytes) || 0;
    if (n < 1024) return n + ' B';
    if (n < 1024 * 1024) return (n / 1024).toFixed(1) + ' KB';
    if (n < 1024 * 1024 * 1024) return (n / (1024 * 1024)).toFixed(2) + ' MB';
    return (n / (1024 * 1024 * 1024)).toFixed(2) + ' GB';
  }

  function formatTime(iso) {
    if (!iso) return 'Just now';
    const d = new Date(iso);
    if (Number.isNaN(d.getTime())) return 'Recently';
    return d.toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' });
  }

  function formatDateShort(iso) {
    if (!iso) return '';
    const d = new Date(iso);
    if (Number.isNaN(d.getTime())) return '';
    return d.toLocaleDateString([], { month: 'short', day: 'numeric', year: 'numeric' });
  }

  function getExt(name) {
    const m = /\.([a-zA-Z0-9]{1,8})$/.exec(name || '');
    return m ? m[1].toLowerCase() : 'file';
  }

  function getExtClass(ext) {
    if (ext === 'pdf') return 'pdf';
    if (['ppt', 'pptx', 'key'].includes(ext)) return 'ppt';
    if (['doc', 'docx', 'txt', 'md', 'rtf', 'c', 'cpp', 'py', 'java', 'js', 'ts', 'html', 'css', 'json', 'sql', 'csv'].includes(ext)) return 'doc';
    if (['png', 'jpg', 'jpeg', 'gif', 'webp', 'svg', 'bmp'].includes(ext)) return 'img';
    return '';
  }

  function sortedSemesters() {
    return [...state.vault.semesters].sort((a, b) => {
      if ((b.year || 0) !== (a.year || 0)) return (b.year || 0) - (a.year || 0);
      return (TERM_ORDER[b.term] || 0) - (TERM_ORDER[a.term] || 0);
    });
  }

  function semesterDisplay(sem) {
    if (!sem) return 'Unassigned';
    return `${sem.term} ${sem.year}`;
  }

  function toast(message, isError = false) {
    const stack = $('toastStack');
    const el = document.createElement('div');
    el.className = 'toast' + (isError ? ' error' : '');
    el.textContent = message;
    stack.appendChild(el);
    setTimeout(() => {
      el.style.opacity = '0';
      el.style.transition = 'opacity 0.2s ease';
      setTimeout(() => el.remove(), 220);
    }, 3200);
  }

  function initTheme() {
    $('themeToggleBtn').addEventListener('click', () => {
      const current = document.documentElement.getAttribute('data-theme') === 'dark' ? 'dark' : 'light';
      const next = current === 'dark' ? 'light' : 'dark';
      document.documentElement.setAttribute('data-theme', next);
      try {
        localStorage.setItem('ewu_vault_theme', next);
      } catch (e) {}
    });
  }

  const IS_LOCAL = ['127.0.0.1', 'localhost'].includes(window.location.hostname);

  function getPreviewUrl(file) {
    if (IS_LOCAL) return `/api/files/${encodeURIComponent(file.id)}/preview`;
    return `./data/uploads/${encodeURIComponent(file.storedName)}`;
  }

  function getDownloadUrl(file) {
    if (IS_LOCAL) return `/api/files/${encodeURIComponent(file.id)}/download`;
    return `./data/uploads/${encodeURIComponent(file.storedName)}`;
  }

  async function loadVault(silent = false) {
    try {
      const prevUpdated = state.vault.updatedAt;
      let data = null;

      if (IS_LOCAL) {
        try {
          const res = await fetch('/api/vault', { cache: 'no-store' });
          if (res.ok) data = await res.json();
        } catch (e) {}
      }

      if (!data) {
        const res = await fetch(`./data/vault.json?t=${Date.now()}`, { cache: 'no-store' });
        if (!res.ok) throw new Error(`HTTP ${res.status}`);
        data = await res.json();
      }

      state.connected = true;
      state.vault = {
        version: data.version || 1,
        updatedAt: data.updatedAt || null,
        semesters: Array.isArray(data.semesters) ? data.semesters : [],
        courses: Array.isArray(data.courses) ? data.courses : [],
        files: Array.isArray(data.files) ? data.files : []
      };

      if (state.expandedCourses.size === 0 && state.vault.courses.length > 0 && !silent) {
        const sems = sortedSemesters();
        if (sems.length > 0) {
          const firstCourse = state.vault.courses.find((c) => c.semesterId === sems[0].id);
          if (firstCourse) state.expandedCourses.add(firstCourse.id);
        }
      }

      updateStatusUI();
      if (!silent || prevUpdated !== state.vault.updatedAt) {
        renderAll();
      }
    } catch (err) {
      state.connected = false;
      updateStatusUI(err.message);
      if (!silent) toast('Could not load archive: ' + err.message, true);
    }
  }

  function updateStatusUI(errMsg) {
    const dot = $('syncStatusDot');
    const text = $('syncStatusText');
    const modeLabel = $('serverModeLabel');

    if (state.connected) {
      dot.className = 'status-dot online';
      text.textContent = `Updated · ${formatTime(state.vault.updatedAt || new Date().toISOString())}`;
      modeLabel.textContent = 'Read-only portal · Preview & download only';
    } else {
      dot.className = 'status-dot offline';
      text.textContent = errMsg ? 'Offline' : 'Reconnecting...';
      modeLabel.textContent = 'Archive offline';
    }
  }

  function fileMatchesFilter(file) {
    if (state.categoryFilter !== 'ALL' && file.category !== state.categoryFilter) return false;
    if (state.search.trim()) {
      const q = state.search.trim().toLowerCase();
      const course = state.vault.courses.find((c) => c.id === file.courseId);
      const sem = state.vault.semesters.find((s) => s.id === file.semesterId);
      const haystack = [
        file.title,
        file.originalName,
        file.category,
        file.notes,
        course ? course.code : '',
        course ? course.title : '',
        sem ? `${sem.term} ${sem.year}` : ''
      ].join(' ').toLowerCase();
      if (!haystack.includes(q)) return false;
    }
    return true;
  }

  function courseMatchesSearch(course) {
    if (!state.search.trim()) return true;
    const q = state.search.trim().toLowerCase();
    return (course.code || '').toLowerCase().includes(q) ||
      (course.title || '').toLowerCase().includes(q) ||
      (course.faculty || '').toLowerCase().includes(q);
  }

  function renderAll() {
    renderSidebarSemesterSelect();
    renderSemesters();
    renderSidebarSummary();
    renderSnapshot();
    const hasFilter = Boolean(state.search.trim() || state.categoryFilter !== 'ALL' || state.sidebarSemester !== 'ALL');
    $('clearFiltersBtn').hidden = !hasFilter;
  }

  function renderSidebarSemesterSelect() {
    const sel = $('sidebarSemesterSelect');
    const prev = state.sidebarSemester;
    const sems = sortedSemesters();
    sel.innerHTML = `<option value="ALL">All Semesters</option>` + sems.map((s) =>
      `<option value="${esc(s.id)}">${esc(semesterDisplay(s))}${s.label ? ' — ' + esc(s.label) : ''}</option>`
    ).join('');
    if (prev !== 'ALL' && sems.some((s) => s.id === prev)) {
      sel.value = prev;
    } else {
      sel.value = 'ALL';
      state.sidebarSemester = 'ALL';
    }
  }

  function renderSemesters() {
    const container = $('semestersContainer');
    let sems = sortedSemesters();
    if (state.sidebarSemester !== 'ALL') {
      sems = sems.filter((s) => s.id === state.sidebarSemester);
    }

    if (sems.length === 0) {
      container.innerHTML = `
        <div class="empty-state">
          <h3>No materials published yet</h3>
          <p>Course materials will appear here automatically once uploaded from the owner&rsquo;s desktop app.</p>
        </div>
      `;
      return;
    }

    const filtering = Boolean(state.search.trim() || state.categoryFilter !== 'ALL');

    container.innerHTML = sems.map((sem) => {
      const semCourses = state.vault.courses.filter((c) => c.semesterId === sem.id);
      const semAllFiles = state.vault.files.filter((f) => f.semesterId === sem.id);
      const semVisibleFiles = semAllFiles.filter(fileMatchesFilter);
      const totalBytes = semAllFiles.reduce((acc, f) => acc + (Number(f.size) || 0), 0);
      const slideCount = semAllFiles.filter((f) => f.category === 'Lecture Slides').length;
      const notesLabCount = semAllFiles.filter((f) => f.category === 'Notes' || f.category === 'Lab Manual').length;
      const pinnedFiles = semVisibleFiles.filter((f) => f.pinned);

      const courseBlocks = semCourses.map((course) => {
        const courseAllFiles = semAllFiles.filter((f) => f.courseId === course.id);
        const courseVisibleFiles = semVisibleFiles.filter((f) => f.courseId === course.id);
        if (filtering && courseVisibleFiles.length === 0 && !courseMatchesSearch(course)) return '';
        if (filtering && state.categoryFilter !== 'ALL' && courseVisibleFiles.length === 0) return '';

        const isExpanded = filtering ? true : state.expandedCourses.has(course.id);
        const courseBytes = courseAllFiles.reduce((acc, f) => acc + (Number(f.size) || 0), 0);
        const latestCat = courseAllFiles.length > 0 ? courseAllFiles[0].category : 'Empty';

        const fileRowsHtml = courseVisibleFiles.length > 0
          ? courseVisibleFiles.map((f) => {
              const ext = getExt(f.originalName);
              const extClass = getExtClass(ext);
              return `
                <div class="file-row file-row-ro" data-file-id="${esc(f.id)}">
                  <div class="file-main" data-action="preview" data-id="${esc(f.id)}" title="Click to preview">
                    <span class="file-ext-badge ${extClass}">${esc(ext.slice(0, 4))}</span>
                    <div class="file-meta">
                      <span class="file-title">
                        ${f.pinned ? '<span class="pin-mark" title="Important">&#9733;</span>' : ''}
                        <span>${esc(f.title || f.originalName)}</span>
                      </span>
                      <span class="file-sub">${esc(f.originalName)}${f.notes ? ' · ' + esc(f.notes) : ''}</span>
                    </div>
                  </div>
                  <div class="hide-sm cell-center"><span class="cat-chip">${esc(f.category)}</span></div>
                  <div class="hide-sm cell-right">${esc(formatBytes(f.size))}</div>
                  <div class="file-actions">
                    <button class="icon-btn" type="button" data-action="preview" data-id="${esc(f.id)}" title="Preview">
                      ${iconEye()}
                    </button>
                    <a class="icon-btn" href="${getDownloadUrl(f)}" download="${esc(f.originalName)}" title="Download">
                      ${iconDownload()}
                    </a>
                  </div>
                </div>
              `;
            }).join('')
          : `<div class="course-empty"><span>${filtering ? 'No matching files in this course.' : 'No materials uploaded for this course yet.'}</span></div>`;

        return `
          <div class="course-block ${isExpanded ? 'expanded' : ''}" data-course-id="${esc(course.id)}">
            <div class="course-row course-row-ro" data-action="toggle-course" data-id="${esc(course.id)}">
              <div class="course-main">
                <span class="chevron">${iconChevron()}</span>
                <span class="course-code-badge">${esc(course.code)}</span>
                <div class="course-titles">
                  <span class="course-title-text">${esc(course.title)}</span>
                  <span class="course-sub-text">${[course.credits ? `${course.credits} CR` : '', course.section, course.faculty].filter(Boolean).join(' · ') || 'Click to view materials'}</span>
                </div>
              </div>
              <div class="hide-sm cell-center">${courseAllFiles.length}</div>
              <div class="hide-sm cell-center"><span class="cat-chip">${esc(latestCat)}</span></div>
              <div class="hide-sm cell-right">${esc(formatBytes(courseBytes))}</div>
            </div>
            ${isExpanded ? `<div class="course-files">${fileRowsHtml}</div>` : ''}
          </div>
        `;
      }).filter(Boolean).join('');

      const pinnedBlock = pinnedFiles.length > 0
        ? `
          <hr class="semester-divider" />
          <div class="pinned-section-head">
            <span class="pinned-title">Pinned &amp; important</span>
            <span class="pinned-sub">Highlighted notes for ${esc(semesterDisplay(sem))}</span>
          </div>
          <div class="pinned-list">
            ${pinnedFiles.slice(0, 5).map((f) => {
              const crs = state.vault.courses.find((c) => c.id === f.courseId);
              return `
                <div class="pinned-item" data-action="preview" data-id="${esc(f.id)}">
                  <div><strong>&#9733; ${esc(f.title || f.originalName)}</strong></div>
                  <span>${esc(crs ? crs.code : '')} &middot; ${esc(f.category)}</span>
                </div>
              `;
            }).join('')}
          </div>
        `
        : '';

      return `
        <div class="semester-box" data-sem-id="${esc(sem.id)}">
          <div class="semester-top">
            <div class="semester-badges">
              <span class="term-chip">${esc(sem.term)}</span>
              <span class="year-chip">${esc(sem.year)}</span>
              <span class="meta-pill">${sem.label ? esc(sem.label) + ' · ' : ''}${semCourses.length} course${semCourses.length === 1 ? '' : 's'}</span>
            </div>
          </div>

          ${semCourses.length > 0 ? `
            <div class="table-head-row table-head-ro">
              <div>COURSE / MATERIAL</div>
              <div class="cell-center">FILES</div>
              <div class="cell-center">TYPE</div>
              <div class="cell-right">SIZE</div>
            </div>
          ` : ''}

          <div class="courses-list">
            ${courseBlocks || `<div class="course-empty"><span>${filtering ? 'No courses or files match your current filter.' : 'No courses added to this semester yet.'}</span></div>`}
          </div>

          ${pinnedBlock}

          <div class="semester-stats-bar">
            <div class="sem-stat">
              <span class="sem-stat-label">Courses</span>
              <span class="sem-stat-val">${semCourses.length}</span>
            </div>
            <div class="sem-stat">
              <span class="sem-stat-label">Total Files</span>
              <span class="sem-stat-val">${semAllFiles.length}</span>
            </div>
            <div class="sem-stat">
              <span class="sem-stat-label">Lecture Slides</span>
              <span class="sem-stat-val">${slideCount}</span>
            </div>
            <div class="sem-stat">
              <span class="sem-stat-label">Notes &amp; Labs</span>
              <span class="sem-stat-val">${notesLabCount}</span>
            </div>
            <div class="sem-stat">
              <span class="sem-stat-label">Archive Size</span>
              <span class="sem-stat-val accent">${esc(formatBytes(totalBytes))}</span>
            </div>
          </div>
        </div>
      `;
    }).join('');
  }

  function renderSidebarSummary() {
    const scopeFiles = state.sidebarSemester === 'ALL'
      ? state.vault.files
      : state.vault.files.filter((f) => f.semesterId === state.sidebarSemester);

    const tbody = $('categorySummaryBody');
    tbody.innerHTML = CATEGORIES.map((cat) => {
      const catFiles = scopeFiles.filter((f) => f.category === cat);
      const size = catFiles.reduce((acc, f) => acc + (Number(f.size) || 0), 0);
      const isActive = state.categoryFilter === cat;
      return `
        <tr class="${isActive ? 'active' : ''}" data-cat="${esc(cat)}" title="Click to filter by ${esc(cat)}">
          <td>${esc(cat)}</td>
          <td class="col-center">${catFiles.length}</td>
          <td class="col-right">${esc(formatBytes(size))}</td>
        </tr>
      `;
    }).join('');

    tbody.querySelectorAll('tr').forEach((tr) => {
      tr.addEventListener('click', () => {
        const cat = tr.getAttribute('data-cat');
        state.categoryFilter = state.categoryFilter === cat ? 'ALL' : cat;
        $('categoryFilterSelect').value = state.categoryFilter;
        renderAll();
      });
    });

    const totalSize = scopeFiles.reduce((acc, f) => acc + (Number(f.size) || 0), 0);
    $('sidebarTotalSize').textContent = formatBytes(totalSize);

    const pct = Math.min(100, Math.max(scopeFiles.length ? 8 : 3, (totalSize / (100 * 1024 * 1024)) * 100));
    $('storageBarFill').style.width = pct.toFixed(1) + '%';

    const semCount = state.sidebarSemester === 'ALL' ? state.vault.semesters.length : 1;
    const crsCount = state.sidebarSemester === 'ALL'
      ? state.vault.courses.length
      : state.vault.courses.filter((c) => c.semesterId === state.sidebarSemester).length;

    $('sidebarTotalsText').textContent = `${semCount} semester${semCount === 1 ? '' : 's'} · ${crsCount} course${crsCount === 1 ? '' : 's'} · ${scopeFiles.length} material${scopeFiles.length === 1 ? '' : 's'} available.`;
  }

  function renderSnapshot() {
    const pinnedCount = state.vault.files.filter((f) => f.pinned).length;

    $('snapshotUpdatedLabel').textContent = state.vault.updatedAt
      ? 'Updated ' + formatTime(state.vault.updatedAt)
      : 'Ready';

    $('snapshotStats').innerHTML = `
      <div class="snap-kpi">
        <div class="snap-kpi-label">Semesters</div>
        <div class="snap-kpi-value">${state.vault.semesters.length}</div>
      </div>
      <div class="snap-kpi">
        <div class="snap-kpi-label">Courses</div>
        <div class="snap-kpi-value">${state.vault.courses.length}</div>
      </div>
      <div class="snap-kpi">
        <div class="snap-kpi-label">Total Files</div>
        <div class="snap-kpi-value">${state.vault.files.length}</div>
      </div>
      <div class="snap-kpi">
        <div class="snap-kpi-label">Pinned</div>
        <div class="snap-kpi-value">${pinnedCount}</div>
      </div>
    `;

    const recent = [...state.vault.files]
      .sort((a, b) => new Date(b.uploadedAt || 0) - new Date(a.uploadedAt || 0))
      .slice(0, 5);

    const listEl = $('recentFilesList');
    if (recent.length === 0) {
      listEl.innerHTML = `<div class="course-empty">No materials uploaded yet.</div>`;
      return;
    }

    listEl.innerHTML = recent.map((f) => {
      const ext = getExt(f.originalName);
      const crs = state.vault.courses.find((c) => c.id === f.courseId);
      const sem = state.vault.semesters.find((s) => s.id === f.semesterId);
      return `
        <div class="recent-row" data-action="preview" data-id="${esc(f.id)}">
          <div class="recent-row-left">
            <span class="file-ext-badge ${getExtClass(ext)}">${esc(ext.slice(0, 4))}</span>
            <div class="file-meta">
              <span class="file-title">${f.pinned ? '<span class="pin-mark">&#9733;</span>' : ''}${esc(f.title || f.originalName)}</span>
              <span class="file-sub">${esc(sem ? semesterDisplay(sem) : '')}${crs ? ' · ' + esc(crs.code) : ''} · ${esc(f.category)}</span>
            </div>
          </div>
          <span class="recent-row-right">${esc(formatBytes(f.size))} &middot; ${esc(formatDateShort(f.uploadedAt))}</span>
        </div>
      `;
    }).join('');
  }

  async function openPreview(file) {
    const sem = state.vault.semesters.find((s) => s.id === file.semesterId);
    const crs = state.vault.courses.find((c) => c.id === file.courseId);
    const previewUrl = getPreviewUrl(file);
    const downloadUrl = getDownloadUrl(file);
    const ext = getExt(file.originalName);

    $('previewEyebrow').textContent = [sem ? semesterDisplay(sem) : '', crs ? crs.code : '', file.category].filter(Boolean).join(' · ');
    $('previewTitle').textContent = file.title || file.originalName;
    $('previewDownloadBtn').href = downloadUrl;
    $('previewDownloadBtn').setAttribute('download', file.originalName || 'download');

    const body = $('previewBody');
    body.innerHTML = `<span style="color:var(--text-muted);font-size:13px;">Loading preview...</span>`;
    $('previewBackdrop').hidden = false;

    if (ext === 'pdf') {
      body.innerHTML = `<iframe class="preview-frame" src="${previewUrl}"></iframe>`;
    } else if (['png', 'jpg', 'jpeg', 'gif', 'webp', 'svg', 'bmp'].includes(ext)) {
      body.innerHTML = `<img class="preview-image" src="${previewUrl}" alt="${esc(file.originalName)}" />`;
    } else if (['mp4', 'webm', 'ogg', 'mov'].includes(ext)) {
      body.innerHTML = `<video controls class="preview-image" src="${previewUrl}" style="max-height:100%;"></video>`;
    } else if (['mp3', 'wav', 'm4a'].includes(ext)) {
      body.innerHTML = `<audio controls src="${previewUrl}" style="width:min(520px,100%);"></audio>`;
    } else if (['txt', 'md', 'csv', 'json', 'js', 'ts', 'py', 'c', 'cpp', 'h', 'java', 'html', 'css', 'sql', 'xml', 'log', 'yml', 'yaml', 'ini', 'sh'].includes(ext)) {
      try {
        const res = await fetch(previewUrl);
        const text = await res.text();
        const pre = document.createElement('pre');
        pre.className = 'preview-text';
        pre.textContent = text;
        body.innerHTML = '';
        body.appendChild(pre);
      } catch (e) {
        body.innerHTML = `<div class="preview-fallback"><h4>Could not load preview</h4><p>${esc(e.message)}</p></div>`;
      }
    } else {
      body.innerHTML = `
        <div class="preview-fallback">
          <div class="file-ext-badge ${getExtClass(ext)}" style="width:52px;height:52px;font-size:13px;margin:0 auto 12px;">${esc(ext.slice(0, 4))}</div>
          <h4>${esc(file.originalName)}</h4>
          <p>${esc(formatBytes(file.size))} &middot; Inline preview isn&rsquo;t available for <code>.${esc(ext)}</code> files. Click below to download.</p>
          <a class="btn-primary-sm" href="${downloadUrl}" download="${esc(file.originalName)}">Download file</a>
        </div>
      `;
    }
  }

  function closePreview() {
    $('previewBackdrop').hidden = true;
    $('previewBody').innerHTML = '';
  }

  function bindEvents() {
    $('searchInput').addEventListener('input', (e) => {
      state.search = e.target.value;
      renderAll();
    });
    $('categoryFilterSelect').addEventListener('change', (e) => {
      state.categoryFilter = e.target.value;
      renderAll();
    });
    $('sidebarSemesterSelect').addEventListener('change', (e) => {
      state.sidebarSemester = e.target.value;
      renderAll();
    });
    $('clearFiltersBtn').addEventListener('click', () => {
      state.search = '';
      state.categoryFilter = 'ALL';
      state.sidebarSemester = 'ALL';
      $('searchInput').value = '';
      $('categoryFilterSelect').value = 'ALL';
      $('sidebarSemesterSelect').value = 'ALL';
      renderAll();
    });

    $('previewCloseBtn').addEventListener('click', closePreview);
    $('previewBackdrop').addEventListener('click', (e) => {
      if (e.target === $('previewBackdrop')) closePreview();
    });
    document.addEventListener('keydown', (e) => {
      if (e.key === 'Escape' && !$('previewBackdrop').hidden) closePreview();
    });

    document.addEventListener('click', (e) => {
      const target = e.target.closest('[data-action]');
      if (!target) return;
      const action = target.getAttribute('data-action');
      const id = target.getAttribute('data-id');

      if (action === 'toggle-course') {
        if (state.expandedCourses.has(id)) state.expandedCourses.delete(id);
        else state.expandedCourses.add(id);
        renderSemesters();
      } else if (action === 'preview') {
        const file = state.vault.files.find((f) => f.id === id);
        if (file) openPreview(file);
      }
    });
  }

  // Minimal inline icons
  function iconChevron() {
    return '<svg viewBox="0 0 24 24" width="14" height="14" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round"><polyline points="9 18 15 12 9 6"/></svg>';
  }
  function iconEye() {
    return '<svg viewBox="0 0 24 24" width="15" height="15" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M1 12s4-8 11-8 11 8 11 8-4 8-11 8-11-8-11-8z"/><circle cx="12" cy="12" r="3"/></svg>';
  }
  function iconDownload() {
    return '<svg viewBox="0 0 24 24" width="15" height="15" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4"/><polyline points="7 10 12 15 17 10"/><line x1="12" y1="15" x2="12" y2="3"/></svg>';
  }

  initTheme();
  bindEvents();
  loadVault(false);

  // Live refresh whenever owner updates materials from EWUVault.exe
  setInterval(() => {
    if (!document.hidden) loadVault(true);
  }, 4000);
})();
