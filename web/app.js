/* ==========================================================================
   EWU Vault — Style B: Modern Tabs & Bento Dashboard (Read-Only SPA)
   Works seamlessly on GitHub Pages (static ./data/) and local server (/api/).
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

  const TERM_ORDER = { Fall: 3, Summer: 2, Spring: 1, Unknown: 0 };
  const TONES = ['blue', 'peach', 'teal', 'violet'];
  const IS_LOCAL = ['127.0.0.1', 'localhost'].includes(window.location.hostname);

  const state = {
    vault: { version: 1, updatedAt: null, semesters: [], courses: [], files: [] },
    activeSemester: 'ALL',
    activeCourseId: null,
    activePreviewFileId: null,
    categoryFilter: 'ALL',
    search: '',
    fileView: 'grid', // 'grid' | 'list'
    sideTab: 'recent', // 'recent' | 'pinned'
    connected: false,
    routeApplied: false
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

  function toneForCode(code) {
    let sum = 0;
    const s = String(code || '');
    for (let i = 0; i < s.length; i++) sum += s.charCodeAt(i);
    return TONES[sum % TONES.length];
  }

  function sortedSemesters() {
    return [...state.vault.semesters].sort((a, b) => {
      const aUnk = a.term === 'Unknown' || !a.year;
      const bUnk = b.term === 'Unknown' || !b.year;
      if (aUnk !== bUnk) return aUnk ? 1 : -1;
      if ((b.year || 0) !== (a.year || 0)) return (b.year || 0) - (a.year || 0);
      return (TERM_ORDER[b.term] || 0) - (TERM_ORDER[a.term] || 0);
    });
  }

  function semesterName(sem) {
    if (!sem) return 'Semester';
    if (sem.term === 'Unknown' || !sem.year) return 'Unknown';
    return `${sem.term} ${sem.year}`;
  }

  function slugify(text) {
    return String(text || '')
      .toLowerCase()
      .trim()
      .replace(/[^a-z0-9]+/g, '-')
      .replace(/^-+|-+$/g, '') || 'item';
  }

  function getSemesterSlug(sem) {
    if (!sem) return '';
    const base = (sem.term === 'Unknown' || !sem.year)
      ? 'unknown'
      : slugify(`${sem.term}-${sem.year}`);
    const dupes = state.vault.semesters.filter((s) => {
      const b = (s.term === 'Unknown' || !s.year) ? 'unknown' : slugify(`${s.term}-${s.year}`);
      return b === base;
    });
    if (dupes.length > 1) {
      return `${base}--${String(sem.id || '').slice(-6).toLowerCase()}`;
    }
    return base;
  }

  function getCourseSlug(crs) {
    if (!crs) return '';
    const base = slugify(crs.code || crs.title || 'course');
    const dupes = state.vault.courses.filter((c) =>
      c.semesterId === crs.semesterId && slugify(c.code || c.title || 'course') === base
    );
    if (dupes.length > 1) {
      return `${base}--${String(crs.id || '').slice(-6).toLowerCase()}`;
    }
    return base;
  }

  function getSemesterHash(sem) {
    if (!sem) return '';
    return `#/semester/${getSemesterSlug(sem)}`;
  }

  function getCourseHash(crs) {
    if (!crs) return '';
    const sem = state.vault.semesters.find((s) => s.id === crs.semesterId);
    return `#/semester/${getSemesterSlug(sem)}/${getCourseSlug(crs)}`;
  }

  function getFileHash(file) {
    if (!file) return '';
    const crs = state.vault.courses.find((c) => c.id === file.courseId);
    const sem = state.vault.semesters.find((s) => s.id === file.semesterId);
    return `#/semester/${getSemesterSlug(sem)}/${getCourseSlug(crs)}/${encodeURIComponent(file.id)}`;
  }

  function getFullShareUrl(hash) {
    const base = window.location.origin + window.location.pathname;
    return hash ? `${base}${hash}` : base;
  }

  function syncUrl(hash, replace = false) {
    const target = hash || (window.location.pathname + window.location.search);
    if (window.location.hash === (hash || '')) return;
    try {
      if (replace) history.replaceState(null, '', target);
      else history.pushState(null, '', target);
    } catch (e) {
      if (hash) window.location.hash = hash;
    }
  }

  async function copyText(text, okMsg) {
    try {
      if (navigator.clipboard && navigator.clipboard.writeText) {
        await navigator.clipboard.writeText(text);
      } else {
        const ta = document.createElement('textarea');
        ta.value = text;
        ta.style.position = 'fixed';
        ta.style.opacity = '0';
        document.body.appendChild(ta);
        ta.select();
        document.execCommand('copy');
        ta.remove();
      }
      toast(okMsg || 'Link copied!');
    } catch (e) {
      toast('Could not copy link', true);
    }
  }

  function iconLink() {
    return '<svg viewBox="0 0 24 24" width="13" height="13" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round"><path d="M10 13a5 5 0 0 0 7.54.54l3-3a5 5 0 0 0-7.07-7.07l-1.72 1.71"/><path d="M14 11a5 5 0 0 0-7.54-.54l-3 3a5 5 0 0 0 7.07 7.07l1.71-1.71"/></svg>';
  }

  function findSemesterBySlug(slug) {
    const lower = String(slug || '').toLowerCase();
    return state.vault.semesters.find((s) =>
      getSemesterSlug(s) === lower || String(s.id || '').toLowerCase() === lower
    ) || null;
  }

  function findCourseBySlug(sem, slug) {
    const lower = String(slug || '').toLowerCase();
    const list = sem
      ? state.vault.courses.filter((c) => c.semesterId === sem.id)
      : state.vault.courses;
    return list.find((c) =>
      getCourseSlug(c) === lower || String(c.id || '').toLowerCase() === lower
    ) || null;
  }

  function applyRouteFromHash() {
    const raw = (window.location.hash || '').replace(/^#\/?/, '');
    if (!raw) {
      state.activeSemester = 'ALL';
      state.activeCourseId = null;
      if (state.activePreviewFileId) closePreview(true);
      renderAll();
      return;
    }

    const parts = raw.split('/').filter(Boolean).map((p) => {
      try { return decodeURIComponent(p); } catch (e) { return p; }
    });

    if (parts[0] === 'semester' && parts[1]) {
      const sem = findSemesterBySlug(parts[1]);
      if (sem) {
        state.activeSemester = sem.id;
        state.activeCourseId = null;
        if (parts[2]) {
          const crs = findCourseBySlug(sem, parts[2]);
          if (crs) {
            state.activeCourseId = crs.id;
          }
        }
        renderAll();
        if (parts[3]) {
          const f = state.vault.files.find((x) => x.id === parts[3]);
          if (f) {
            openPreview(f, true);
            return;
          }
        }
        if (state.activePreviewFileId) closePreview(true);
        return;
      }
    }

    // Fallback: direct file ID match (#/file/<id>)
    if (parts[0] === 'file' && parts[1]) {
      const f = state.vault.files.find((x) => x.id === parts[1]);
      if (f) {
        state.activeSemester = f.semesterId;
        state.activeCourseId = f.courseId;
        renderAll();
        openPreview(f, true);
        return;
      }
    }

    renderAll();
  }

  function getPreviewUrl(file) {
    if (IS_LOCAL) return `/api/files/${encodeURIComponent(file.id)}/preview`;
    return `./data/uploads/${encodeURIComponent(file.storedName)}`;
  }

  function getDownloadUrl(file) {
    if (IS_LOCAL) return `/api/files/${encodeURIComponent(file.id)}/download`;
    return `./data/uploads/${encodeURIComponent(file.storedName)}`;
  }

  function toast(msg, isError = false) {
    const el = document.createElement('div');
    el.className = 'toast' + (isError ? ' error' : '');
    el.textContent = msg;
    $('toastStack').appendChild(el);
    setTimeout(() => el.remove(), 3200);
  }

  function initTheme() {
    $('themeToggleBtn').addEventListener('click', () => {
      const next = document.documentElement.getAttribute('data-theme') === 'dark' ? 'light' : 'dark';
      document.documentElement.setAttribute('data-theme', next);
      try { localStorage.setItem('ewu_vault_theme', next); } catch (e) {}
    });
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

      if (state.activeCourseId && !state.vault.courses.some((c) => c.id === state.activeCourseId)) {
        state.activeCourseId = null;
      }

      updateStatusUI();
      if (!state.routeApplied) {
        state.routeApplied = true;
        applyRouteFromHash();
      } else if (!silent || prevUpdated !== state.vault.updatedAt) {
        renderAll();
      }
    } catch (err) {
      state.connected = false;
      updateStatusUI(err.message);
      if (!silent) toast('Failed to load archive: ' + err.message, true);
    }
  }

  function updateStatusUI(errMsg) {
    const dot = $('syncStatusDot');
    const txt = $('syncStatusText');
    if (state.connected) {
      dot.className = 'status-dot online';
      txt.textContent = `Updated · ${formatTime(state.vault.updatedAt)}`;
    } else {
      dot.className = 'status-dot offline';
      txt.textContent = errMsg ? 'Offline' : 'Loading...';
    }
  }

  function scopeCourses() {
    if (state.activeSemester === 'ALL') return state.vault.courses;
    return state.vault.courses.filter((c) => c.semesterId === state.activeSemester);
  }

  function scopeFiles() {
    if (state.activeSemester === 'ALL') return state.vault.files;
    return state.vault.files.filter((f) => f.semesterId === state.activeSemester);
  }

  function fileMatches(f, q, cat) {
    if (cat !== 'ALL' && f.category !== cat) return false;
    if (q) {
      const crs = state.vault.courses.find((c) => c.id === f.courseId);
      const sem = state.vault.semesters.find((s) => s.id === f.semesterId);
      const hay = [
        f.title, f.originalName, f.category, f.notes,
        crs ? crs.code : '', crs ? crs.title : '',
        sem ? semesterName(sem) : ''
      ].join(' ').toLowerCase();
      if (!hay.includes(q)) return false;
    }
    return true;
  }

  function renderAll() {
    renderHeroKpis();
    renderSemesterTabs();

    const q = state.search.trim().toLowerCase();
    $('clearSearchBtn').hidden = !q;

    const showDetail = Boolean(state.activeCourseId || q);
    $('courseDetailSection').hidden = !showDetail;
    $('overviewSection').hidden = showDetail;

    if (showDetail) {
      renderDetailView(q);
    } else {
      renderCourseGrid();
      renderCategoryTiles();
      renderSideFileList();
    }
  }

  function renderHeroKpis() {
    const totalBytes = state.vault.files.reduce((a, f) => a + (Number(f.size) || 0), 0);
    $('heroKpiGrid').innerHTML = `
      <div class="hero-kpi">
        <div class="hero-kpi-label">Semesters</div>
        <div class="hero-kpi-val">${state.vault.semesters.length}</div>
      </div>
      <div class="hero-kpi">
        <div class="hero-kpi-label">Courses</div>
        <div class="hero-kpi-val">${state.vault.courses.length}</div>
      </div>
      <div class="hero-kpi">
        <div class="hero-kpi-label">Total Files</div>
        <div class="hero-kpi-val">${state.vault.files.length}</div>
      </div>
      <div class="hero-kpi">
        <div class="hero-kpi-label">Archive Size</div>
        <div class="hero-kpi-val peach">${esc(formatBytes(totalBytes))}</div>
      </div>
    `;
  }

  function renderSemesterTabs() {
    const sems = sortedSemesters();
    const tabs = [
      { id: 'ALL', label: 'All Semesters', count: state.vault.courses.length },
      ...sems.map((s) => ({
        id: s.id,
        label: semesterName(s),
        count: state.vault.courses.filter((c) => c.semesterId === s.id).length
      }))
    ];

    $('semesterTabs').innerHTML = tabs.map((t) => `
      <button class="sem-tab ${state.activeSemester === t.id ? 'active' : ''}" type="button" data-sem-tab="${esc(t.id)}" role="tab" title="${t.count} course${t.count === 1 ? '' : 's'}">
        <span>${esc(t.label)}</span>
        <span class="sem-tab-count">${t.count}</span>
      </button>
    `).join('');

    $('semesterTabs').querySelectorAll('[data-sem-tab]').forEach((btn) => {
      btn.addEventListener('click', () => {
        const nextId = btn.getAttribute('data-sem-tab');
        state.activeSemester = nextId;
        state.activeCourseId = null;
        const semObj = nextId === 'ALL' ? null : state.vault.semesters.find((s) => s.id === nextId);
        syncUrl(semObj ? getSemesterHash(semObj) : '');
        renderAll();
      });
    });
  }

  function renderCourseGrid() {
    const semObj = state.vault.semesters.find((s) => s.id === state.activeSemester);
    if (semObj && semObj.term === 'Unknown') {
      $('coursesEyebrow').textContent = (semObj.label || 'OTHER FACULTY RESOURCES').toUpperCase();
      $('coursesHeading').textContent = 'Unknown — Other Faculty Resources';
    } else {
      $('coursesEyebrow').textContent = semObj ? semesterName(semObj).toUpperCase() : 'ALL SEMESTERS';
      $('coursesHeading').textContent = semObj ? `${semesterName(semObj)} Courses` : 'All Courses';
    }

    const copySemBtn = $('copySemesterLinkBtn');
    if (copySemBtn) {
      copySemBtn.hidden = !semObj;
      copySemBtn.onclick = semObj
        ? () => copyText(getFullShareUrl(getSemesterHash(semObj)), `${semesterName(semObj)} link copied!`)
        : null;
    }

    let courses = scopeCourses();
    if (state.categoryFilter !== 'ALL') {
      courses = courses.filter((c) =>
        state.vault.files.some((f) => f.courseId === c.id && f.category === state.categoryFilter)
      );
    }

    $('coursesCountPill').textContent = `${courses.length} course${courses.length === 1 ? '' : 's'}`;

    const grid = $('courseBentoGrid');
    if (courses.length === 0) {
      grid.innerHTML = `
        <div class="empty-state">
          <h3>No matching courses</h3>
          <p>Try switching semester tabs or clearing the category filter.</p>
        </div>
      `;
      return;
    }

    // Sort newest semester first, then code
    const semMap = new Map(state.vault.semesters.map((s) => [s.id, s]));
    courses = [...courses].sort((a, b) => {
      const sa = semMap.get(a.semesterId);
      const sb = semMap.get(b.semesterId);
      const aUnk = !sa || sa.term === 'Unknown' || !sa.year;
      const bUnk = !sb || sb.term === 'Unknown' || !sb.year;
      if (aUnk !== bUnk) return aUnk ? 1 : -1;
      const ya = sa ? (sa.year || 0) : 0, yb = sb ? (sb.year || 0) : 0;
      if (yb !== ya) return yb - ya;
      const ta = sa ? (TERM_ORDER[sa.term] || 0) : 0;
      const tb = sb ? (TERM_ORDER[sb.term] || 0) : 0;
      if (tb !== ta) return tb - ta;
      return (a.code || '').localeCompare(b.code || '');
    });

    grid.innerHTML = courses.map((c) => {
      const files = state.vault.files.filter((f) => f.courseId === c.id);
      const bytes = files.reduce((a, f) => a + (Number(f.size) || 0), 0);
      const sem = semMap.get(c.semesterId);
      const tone = toneForCode(c.code);

      const catCounts = {};
      files.forEach((f) => {
        catCounts[f.category] = (catCounts[f.category] || 0) + 1;
      });
      const chips = Object.entries(catCounts).slice(0, 3).map(([k, v]) =>
        `<span class="mini-chip">${v} ${esc(k.replace('Lecture ', '').replace(' / PDF', ''))}</span>`
      ).join('');

      const metaParts = [
        c.credits ? `${c.credits} CR` : '',
        c.section ? `Sec ${c.section}` : '',
        c.faculty || ''
      ].filter(Boolean).join(' · ');

      return `
        <article class="course-card tone-${tone}" data-open-course="${esc(c.id)}">
          <div class="course-card-top">
            <span class="course-code-pill">${esc(c.code)}</span>
            <div class="course-card-top-right">
              <span class="course-sem-tag">${esc(semesterName(sem))}</span>
              <button class="card-link-btn" type="button" data-copy-course="${esc(c.id)}" title="Copy unique link to ${esc(c.code)}">${iconLink()}</button>
            </div>
          </div>
          <div>
            <h3 class="course-card-title">${esc(c.title)}</h3>
            <p class="course-card-meta">${esc(metaParts || 'Course archive')}</p>
          </div>
          ${chips ? `<div class="course-chip-row">${chips}</div>` : ''}
          <div class="course-card-foot">
            <span class="course-foot-stats">${files.length} file${files.length === 1 ? '' : 's'} &middot; ${esc(formatBytes(bytes))}</span>
            <span class="course-foot-arrow">Open &rarr;</span>
          </div>
        </article>
      `;
    }).join('');

    grid.querySelectorAll('[data-copy-course]').forEach((btn) => {
      btn.addEventListener('click', (e) => {
        e.stopPropagation();
        const c = state.vault.courses.find((x) => x.id === btn.getAttribute('data-copy-course'));
        if (c) copyText(getFullShareUrl(getCourseHash(c)), `${c.code} link copied!`);
      });
    });

    grid.querySelectorAll('[data-open-course]').forEach((card) => {
      card.addEventListener('click', () => {
        const cid = card.getAttribute('data-open-course');
        state.activeCourseId = cid;
        const c = state.vault.courses.find((x) => x.id === cid);
        if (c) {
          state.activeSemester = c.semesterId;
          syncUrl(getCourseHash(c));
        }
        renderAll();
        window.scrollTo({ top: 0, behavior: 'smooth' });
      });
    });
  }

  function renderCategoryTiles() {
    const files = scopeFiles();
    const maxCount = Math.max(1, ...CATEGORIES.map((cat) => files.filter((f) => f.category === cat).length));
    $('resetCatBtn').hidden = state.categoryFilter === 'ALL';

    $('categoryTiles').innerHTML = CATEGORIES.map((cat) => {
      const catFiles = files.filter((f) => f.category === cat);
      const size = catFiles.reduce((a, f) => a + (Number(f.size) || 0), 0);
      const pct = catFiles.length ? Math.max(10, Math.round((catFiles.length / maxCount) * 100)) : 0;
      const active = state.categoryFilter === cat;
      return `
        <div class="cat-tile ${active ? 'active' : ''}" data-cat-tile="${esc(cat)}">
          <div class="cat-tile-top">
            <span class="cat-tile-name">${esc(cat)}</span>
            <span class="cat-tile-count">${catFiles.length}</span>
          </div>
          <div class="cat-tile-size">${esc(formatBytes(size))}</div>
          <div class="cat-tile-bar"><div class="cat-tile-fill" style="width:${pct}%"></div></div>
        </div>
      `;
    }).join('');

    $('categoryTiles').querySelectorAll('[data-cat-tile]').forEach((el) => {
      el.addEventListener('click', () => {
        const cat = el.getAttribute('data-cat-tile');
        state.categoryFilter = state.categoryFilter === cat ? 'ALL' : cat;
        $('categoryFilterSelect').value = state.categoryFilter;
        renderAll();
      });
    });
  }

  function renderSideFileList() {
    const files = scopeFiles();
    const list = state.sideTab === 'pinned'
      ? files.filter((f) => f.pinned)
      : [...files].sort((a, b) => new Date(b.uploadedAt || 0) - new Date(a.uploadedAt || 0));

    $('sideListEyebrow').textContent = state.sideTab === 'pinned' ? 'STARRED NOTES' : 'RECENTLY ADDED';
    $('sideListTitle').textContent = state.sideTab === 'pinned' ? 'Pinned materials' : 'Latest uploads';

    const el = $('sideFileList');
    if (list.length === 0) {
      el.innerHTML = `<div class="empty-state" style="padding:20px;"><p>${state.sideTab === 'pinned' ? 'No pinned materials in this semester yet.' : 'No files uploaded yet.'}</p></div>`;
      return;
    }

    el.innerHTML = list.slice(0, 6).map((f) => {
      const ext = getExt(f.originalName);
      const crs = state.vault.courses.find((c) => c.id === f.courseId);
      return `
        <div class="compact-file-row" data-preview="${esc(f.id)}">
          <span class="file-ext-badge ${getExtClass(ext)}">${esc(ext.slice(0, 4))}</span>
          <div class="compact-file-info">
            <div class="compact-file-title">${f.pinned ? '<span class="pin-mark">&#9733;</span> ' : ''}${esc(f.title || f.originalName)}</div>
            <div class="compact-file-sub">${esc(crs ? crs.code : '')} &middot; ${esc(f.category)} &middot; ${esc(formatDateShort(f.uploadedAt))}</div>
          </div>
          <span class="compact-file-size">${esc(formatBytes(f.size))}</span>
        </div>
      `;
    }).join('');

    el.querySelectorAll('[data-preview]').forEach((row) => {
      row.addEventListener('click', () => {
        const f = state.vault.files.find((x) => x.id === row.getAttribute('data-preview'));
        if (f) openPreview(f);
      });
    });
  }

  function renderDetailView(q) {
    const crs = state.activeCourseId ? state.vault.courses.find((c) => c.id === state.activeCourseId) : null;
    const sem = crs ? state.vault.semesters.find((s) => s.id === crs.semesterId) : null;
    const baseFiles = crs ? state.vault.files.filter((f) => f.courseId === crs.id) : scopeFiles();
    const visibleFiles = baseFiles.filter((f) => fileMatches(f, q, state.categoryFilter));
    const totalBytes = visibleFiles.reduce((a, f) => a + (Number(f.size) || 0), 0);

    const catPills = ['ALL', ...CATEGORIES].map((cat) => {
      const cnt = cat === 'ALL'
        ? baseFiles.filter((f) => fileMatches(f, q, 'ALL')).length
        : baseFiles.filter((f) => fileMatches(f, q, cat)).length;
      if (cat !== 'ALL' && cnt === 0) return '';
      return `<button class="cat-pill-btn ${state.categoryFilter === cat ? 'active' : ''}" type="button" data-pill-cat="${esc(cat)}">${cat === 'ALL' ? 'All' : esc(cat)} (${cnt})</button>`;
    }).join('');

    const contentHtml = visibleFiles.length === 0
      ? `<div class="empty-state"><h3>No matching files</h3><p>Try a different search word or category filter.</p></div>`
      : state.fileView === 'grid'
        ? `<div class="files-bento-grid">${visibleFiles.map(renderFileCard).join('')}</div>`
        : `<div class="files-table">${visibleFiles.map(renderFileListRow).join('')}</div>`;

    const sec = $('courseDetailSection');
    sec.innerHTML = `
      <div class="detail-top">
        <div>
          <button class="back-btn" id="backToOverviewBtn" type="button">&larr; Back to courses</button>
          <h2 class="detail-title">${crs ? `${esc(crs.code)} — ${esc(crs.title)}` : `Search results for "${esc(state.search.trim())}"`}</h2>
          <p class="detail-meta">${crs ? [semesterName(sem), crs.credits ? `${crs.credits} CR` : '', crs.section ? `Sec ${crs.section}` : '', crs.faculty || ''].filter(Boolean).join(' · ') : `${visibleFiles.length} matching file${visibleFiles.length === 1 ? '' : 's'}`} &middot; ${esc(formatBytes(totalBytes))}</p>
        </div>

        <div class="detail-actions-row">
          ${crs ? `<button class="btn-copy-link" id="copyCourseLinkBtn" type="button" title="Copy unique link to ${esc(crs.code)}">${iconLink()}<span>Copy link</span></button>` : ''}
          <div class="view-toggle">
            <button class="view-btn ${state.fileView === 'grid' ? 'active' : ''}" type="button" data-view="grid">Grid</button>
            <button class="view-btn ${state.fileView === 'list' ? 'active' : ''}" type="button" data-view="list">List</button>
          </div>
        </div>
      </div>

      <div class="cat-pills-row">${catPills}</div>
      ${contentHtml}
    `;

    const copyCourseBtn = sec.querySelector('#copyCourseLinkBtn');
    if (copyCourseBtn && crs) {
      copyCourseBtn.addEventListener('click', () => {
        copyText(getFullShareUrl(getCourseHash(crs)), `${crs.code} link copied!`);
      });
    }

    sec.querySelector('#backToOverviewBtn').addEventListener('click', () => {
      state.activeCourseId = null;
      if (state.search) {
        state.search = '';
        $('searchInput').value = '';
      }
      const semObj = state.activeSemester === 'ALL' ? null : state.vault.semesters.find((s) => s.id === state.activeSemester);
      syncUrl(semObj ? getSemesterHash(semObj) : '');
      renderAll();
    });

    sec.querySelectorAll('[data-view]').forEach((b) => {
      b.addEventListener('click', () => {
        state.fileView = b.getAttribute('data-view');
        renderDetailView(q);
      });
    });

    sec.querySelectorAll('[data-pill-cat]').forEach((b) => {
      b.addEventListener('click', () => {
        state.categoryFilter = b.getAttribute('data-pill-cat');
        $('categoryFilterSelect').value = state.categoryFilter;
        renderDetailView(q);
      });
    });

    sec.querySelectorAll('[data-copy-file]').forEach((btn) => {
      btn.addEventListener('click', (e) => {
        e.stopPropagation();
        const f = state.vault.files.find((x) => x.id === btn.getAttribute('data-copy-file'));
        if (f) copyText(getFullShareUrl(getFileHash(f)), 'Resource link copied!');
      });
    });

    sec.querySelectorAll('[data-preview]').forEach((el) => {
      el.addEventListener('click', () => {
        const f = state.vault.files.find((x) => x.id === el.getAttribute('data-preview'));
        if (f) openPreview(f);
      });
    });
  }

  function renderFileCard(f) {
    const ext = getExt(f.originalName);
    const crs = state.vault.courses.find((c) => c.id === f.courseId);
    return `
      <div class="file-card">
        <div class="file-card-head">
          <span class="file-ext-badge ${getExtClass(ext)}">${esc(ext.slice(0, 4))}</span>
          <span class="cat-chip">${esc(f.category)}</span>
        </div>
        <div>
          <div class="file-card-title" data-preview="${esc(f.id)}">${f.pinned ? '<span class="pin-mark">&#9733;</span> ' : ''}${esc(f.title || f.originalName)}</div>
          <div class="file-card-sub" title="${esc(f.originalName)}">${!state.activeCourseId && crs ? esc(crs.code) + ' · ' : ''}${esc(formatBytes(f.size))} &middot; ${esc(formatDateShort(f.uploadedAt))}</div>
        </div>
        <div class="file-card-foot">
          <div class="file-card-actions">
            <button class="btn-chip-action" type="button" data-preview="${esc(f.id)}">Preview</button>
            <button class="card-link-btn" type="button" data-copy-file="${esc(f.id)}" title="Copy unique link to this file">${iconLink()}</button>
          </div>
          <a class="btn-chip-action primary" href="${getDownloadUrl(f)}" download="${esc(f.originalName)}">Download</a>
        </div>
      </div>
    `;
  }

  function renderFileListRow(f) {
    const ext = getExt(f.originalName);
    const crs = state.vault.courses.find((c) => c.id === f.courseId);
    return `
      <div class="file-list-row">
        <div class="file-list-main" data-preview="${esc(f.id)}">
          <span class="file-ext-badge ${getExtClass(ext)}">${esc(ext.slice(0, 4))}</span>
          <div class="file-list-meta">
            <div class="file-list-title">${f.pinned ? '<span class="pin-mark">&#9733;</span> ' : ''}${esc(f.title || f.originalName)}</div>
            <div class="file-list-sub">${!state.activeCourseId && crs ? esc(crs.code) + ' · ' : ''}${esc(f.originalName)}${f.notes ? ' · ' + esc(f.notes) : ''}</div>
          </div>
        </div>
        <div class="hide-sm"><span class="cat-chip">${esc(f.category)}</span></div>
        <div class="hide-sm" style="font-size:12px;color:var(--text-muted);text-align:right;font-variant-numeric:tabular-nums;">${esc(formatBytes(f.size))}</div>
        <div class="file-actions">
          <button class="card-link-btn" type="button" data-copy-file="${esc(f.id)}" title="Copy unique link to this file">${iconLink()}</button>
          <button class="btn-chip-action" type="button" data-preview="${esc(f.id)}">Preview</button>
          <a class="btn-chip-action primary" href="${getDownloadUrl(f)}" download="${esc(f.originalName)}">Download</a>
        </div>
      </div>
    `;
  }

  async function openPreview(file, fromRoute = false) {
    const sem = state.vault.semesters.find((s) => s.id === file.semesterId);
    const crs = state.vault.courses.find((c) => c.id === file.courseId);
    const previewUrl = getPreviewUrl(file);
    const downloadUrl = getDownloadUrl(file);
    const ext = getExt(file.originalName);
    const fileHash = getFileHash(file);

    state.activePreviewFileId = file.id;
    if (!fromRoute) syncUrl(fileHash);

    $('previewEyebrow').textContent = [semesterName(sem), crs ? crs.code : '', file.category].filter(Boolean).join(' · ');
    $('previewTitle').textContent = file.title || file.originalName;
    $('previewDownloadBtn').href = downloadUrl;
    $('previewDownloadBtn').setAttribute('download', file.originalName || 'download');
    const pCopyBtn = $('previewCopyLinkBtn');
    if (pCopyBtn) {
      pCopyBtn.onclick = () => copyText(getFullShareUrl(fileHash), 'Resource link copied!');
    }

    const body = $('previewBody');
    body.innerHTML = `<span style="color:var(--text-muted);font-size:13px;">Loading preview...</span>`;
    $('previewBackdrop').hidden = false;

    if (ext === 'pdf') {
      body.innerHTML = `<iframe class="preview-frame" src="${previewUrl}"></iframe>`;
    } else if (['png', 'jpg', 'jpeg', 'gif', 'webp', 'svg', 'bmp'].includes(ext)) {
      body.innerHTML = `<img class="preview-image" src="${previewUrl}" alt="${esc(file.originalName)}" />`;
    } else if (['mp4', 'webm', 'ogg', 'mov'].includes(ext)) {
      body.innerHTML = `<video controls class="preview-image" src="${previewUrl}"></video>`;
    } else if (['mp3', 'wav', 'm4a'].includes(ext)) {
      body.innerHTML = `<audio controls src="${previewUrl}" style="width:min(520px,100%);"></audio>`;
    } else if (['txt', 'md', 'csv', 'json', 'js', 'ts', 'py', 'c', 'cpp', 'h', 'java', 'html', 'css', 'sql', 'xml', 'log', 'yml', 'yaml'].includes(ext)) {
      try {
        const res = await fetch(previewUrl);
        const pre = document.createElement('pre');
        pre.className = 'preview-text';
        pre.textContent = await res.text();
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

  function closePreview(fromRoute = false) {
    state.activePreviewFileId = null;
    $('previewBackdrop').hidden = true;
    $('previewBody').innerHTML = '';
    if (!fromRoute) {
      const crs = state.activeCourseId ? state.vault.courses.find((c) => c.id === state.activeCourseId) : null;
      const sem = state.activeSemester !== 'ALL' ? state.vault.semesters.find((s) => s.id === state.activeSemester) : null;
      if (crs) syncUrl(getCourseHash(crs));
      else if (sem) syncUrl(getSemesterHash(sem));
      else syncUrl('');
    }
  }

  function bindEvents() {
    $('brandHome').addEventListener('click', (e) => {
      e.preventDefault();
      state.activeSemester = 'ALL';
      state.activeCourseId = null;
      state.categoryFilter = 'ALL';
      state.search = '';
      $('searchInput').value = '';
      $('categoryFilterSelect').value = 'ALL';
      syncUrl('');
      renderAll();
    });

    window.addEventListener('hashchange', () => {
      if (state.connected) applyRouteFromHash();
    });

    $('searchInput').addEventListener('input', (e) => {
      state.search = e.target.value;
      renderAll();
    });

    $('clearSearchBtn').addEventListener('click', () => {
      state.search = '';
      $('searchInput').value = '';
      renderAll();
    });

    $('categoryFilterSelect').addEventListener('change', (e) => {
      state.categoryFilter = e.target.value;
      renderAll();
    });

    $('resetCatBtn').addEventListener('click', () => {
      state.categoryFilter = 'ALL';
      $('categoryFilterSelect').value = 'ALL';
      renderAll();
    });

    document.querySelectorAll('.mini-tab').forEach((btn) => {
      btn.addEventListener('click', () => {
        document.querySelectorAll('.mini-tab').forEach((b) => b.classList.remove('active'));
        btn.classList.add('active');
        state.sideTab = btn.getAttribute('data-side');
        renderSideFileList();
      });
    });

    $('previewCloseBtn').addEventListener('click', () => closePreview(false));
    $('previewBackdrop').addEventListener('click', (e) => {
      if (e.target === $('previewBackdrop')) closePreview(false);
    });
    document.addEventListener('keydown', (e) => {
      if (e.key === 'Escape' && !$('previewBackdrop').hidden) closePreview(false);
    });
  }

  initTheme();
  bindEvents();
  loadVault(false);

  setInterval(() => {
    if (!document.hidden) loadVault(true);
  }, 6000);
})();
