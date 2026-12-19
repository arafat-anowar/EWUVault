'use strict';

/**
 * EWU Vault — Zero-dependency Node.js Local Server
 * Serves the responsive website (web/) and shares the exact same data/vault.json
 * and data/uploads/ storage with EWUVault.exe (PC Desktop App).
 */

const http = require('http');
const fs = require('fs');
const path = require('path');
const crypto = require('crypto');
const { execFile } = require('child_process');

const PORT = Number(process.env.PORT) || 3847;
const HOST = process.env.HOST || '127.0.0.1';
const ROOT_DIR = __dirname;
const WEB_DIR = path.join(ROOT_DIR, 'web');
const DATA_DIR = path.join(ROOT_DIR, 'data');
const UPLOADS_DIR = path.join(DATA_DIR, 'uploads');
const VAULT_FILE = path.join(DATA_DIR, 'vault.json');

const MIME_TYPES = {
  '.html': 'text/html; charset=utf-8',
  '.css': 'text/css; charset=utf-8',
  '.js': 'application/javascript; charset=utf-8',
  '.json': 'application/json; charset=utf-8',
  '.svg': 'image/svg+xml',
  '.png': 'image/png',
  '.jpg': 'image/jpeg',
  '.jpeg': 'image/jpeg',
  '.gif': 'image/gif',
  '.webp': 'image/webp',
  '.bmp': 'image/bmp',
  '.ico': 'image/x-icon',
  '.pdf': 'application/pdf',
  '.txt': 'text/plain; charset=utf-8',
  '.md': 'text/plain; charset=utf-8',
  '.csv': 'text/csv; charset=utf-8',
  '.xml': 'application/xml; charset=utf-8',
  '.log': 'text/plain; charset=utf-8',
  '.c': 'text/plain; charset=utf-8',
  '.cpp': 'text/plain; charset=utf-8',
  '.h': 'text/plain; charset=utf-8',
  '.py': 'text/plain; charset=utf-8',
  '.java': 'text/plain; charset=utf-8',
  '.sql': 'text/plain; charset=utf-8',
  '.doc': 'application/msword',
  '.docx': 'application/vnd.openxmlformats-officedocument.wordprocessingml.document',
  '.ppt': 'application/vnd.ms-powerpoint',
  '.pptx': 'application/vnd.openxmlformats-officedocument.presentationml.presentation',
  '.xls': 'application/vnd.ms-excel',
  '.xlsx': 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet',
  '.zip': 'application/zip',
  '.rar': 'application/vnd.rar',
  '.7z': 'application/x-7z-compressed',
  '.mp4': 'video/mp4',
  '.webm': 'video/webm',
  '.mp3': 'audio/mpeg',
  '.wav': 'audio/wav'
};

function genId(prefix) {
  return `${prefix}_${Date.now().toString(36)}_${crypto.randomBytes(3).toString('hex')}`;
}

function safeExt(filename) {
  const ext = path.extname(filename || '').toLowerCase();
  return /^\.[a-z0-9]{1,10}$/.test(ext) ? ext : '';
}

function getMime(filename, fallback) {
  const ext = path.extname(filename || '').toLowerCase();
  return MIME_TYPES[ext] || fallback || 'application/octet-stream';
}

function ensureStorage() {
  fs.mkdirSync(UPLOADS_DIR, { recursive: true });
  if (!fs.existsSync(VAULT_FILE)) {
    const now = new Date().toISOString();
    const semId = 'sem_fall_2026';
    const c1 = 'crs_cse103';
    const c2 = 'crs_mat101';
    const f1 = 'fil_welcome_notes';
    const f2 = 'fil_formula_sheet';

    const note1 = `# CSE103 — Structured Programming\n\n## Week 01 Lecture Outline\n- Introduction to C programming & compilers\n- Variables, data types, and format specifiers\n- Flowcharts and pseudocode\n- Conditional statements (if / else / switch)\n\n> Tip: You can edit, rename, delete, or replace this sample file from either the Website or EWUVault.exe!\n`;
    const note2 = `MAT101 — Differential & Integral Calculus\n=========================================\n\nQuick Formula Sheet (Sample)\n- d/dx (x^n) = n * x^(n-1)\n- d/dx (sin x) = cos x\n- d/dx (cos x) = -sin x\n- d/dx (e^x) = e^x\n- d/dx (ln x) = 1/x\n`;

    fs.writeFileSync(path.join(UPLOADS_DIR, `${f1}.md`), note1, 'utf8');
    fs.writeFileSync(path.join(UPLOADS_DIR, `${f2}.txt`), note2, 'utf8');

    const seed = {
      version: 1,
      updatedAt: now,
      semesters: [
        {
          id: semId,
          term: 'Fall',
          year: 2026,
          label: 'Sample Semester',
          createdAt: now
        }
      ],
      courses: [
        {
          id: c1,
          semesterId: semId,
          code: 'CSE103',
          title: 'Structured Programming',
          credits: 3,
          section: 'Sec 01',
          faculty: 'Sample Faculty',
          createdAt: now
        },
        {
          id: c2,
          semesterId: semId,
          code: 'MAT101',
          title: 'Differential Calculus',
          credits: 3,
          section: 'Sec 02',
          faculty: 'Sample Faculty',
          createdAt: now
        }
      ],
      files: [
        {
          id: f1,
          semesterId: semId,
          courseId: c1,
          title: 'Week 01 — C Basics & Flowcharts',
          originalName: 'CSE103_Week01_Notes.md',
          storedName: `${f1}.md`,
          category: 'Notes',
          mimeType: 'text/plain; charset=utf-8',
          size: Buffer.byteLength(note1, 'utf8'),
          notes: 'Sample note — edit or delete anytime.',
          pinned: true,
          uploadedAt: now,
          updatedAt: now
        },
        {
          id: f2,
          semesterId: semId,
          courseId: c2,
          title: 'Derivative Formula Sheet',
          originalName: 'MAT101_Formula_Sheet.txt',
          storedName: `${f2}.txt`,
          category: 'Past Questions',
          mimeType: 'text/plain; charset=utf-8',
          size: Buffer.byteLength(note2, 'utf8'),
          notes: 'Quick reference for Midterm.',
          pinned: false,
          uploadedAt: now,
          updatedAt: now
        }
      ]
    };
    saveVault(seed);
  }
}

function loadVault() {
  ensureStorage();
  try {
    const raw = fs.readFileSync(VAULT_FILE, 'utf8').replace(/^\uFEFF/, '');
    const parsed = JSON.parse(raw);
    return {
      version: parsed.version || 1,
      updatedAt: parsed.updatedAt || new Date().toISOString(),
      semesters: Array.isArray(parsed.semesters) ? parsed.semesters : [],
      courses: Array.isArray(parsed.courses) ? parsed.courses : [],
      files: Array.isArray(parsed.files) ? parsed.files : []
    };
  } catch (err) {
    return {
      version: 1,
      updatedAt: new Date().toISOString(),
      semesters: [],
      courses: [],
      files: []
    };
  }
}

function saveVault(vault) {
  fs.mkdirSync(DATA_DIR, { recursive: true });
  vault.updatedAt = new Date().toISOString();
  const tmp = VAULT_FILE + '.tmp';
  fs.writeFileSync(tmp, JSON.stringify(vault, null, 2), 'utf8');
  fs.renameSync(tmp, VAULT_FILE);
}

function sendJson(res, status, data) {
  const payload = JSON.stringify(data);
  res.writeHead(status, {
    'Content-Type': 'application/json; charset=utf-8',
    'Cache-Control': 'no-store'
  });
  res.end(payload);
}

function readJsonBody(req) {
  return new Promise((resolve, reject) => {
    let total = 0;
    const chunks = [];
    req.on('data', (chunk) => {
      total += chunk.length;
      if (total > 2 * 1024 * 1024) {
        reject(new Error('JSON body too large'));
        req.destroy();
        return;
      }
      chunks.push(chunk);
    });
    req.on('end', () => {
      if (chunks.length === 0) return resolve({});
      try {
        resolve(JSON.parse(Buffer.concat(chunks).toString('utf8')));
      } catch (e) {
        reject(new Error('Invalid JSON payload'));
      }
    });
    req.on('error', reject);
  });
}

function deleteDiskFile(storedName) {
  if (!storedName) return;
  const full = path.join(UPLOADS_DIR, path.basename(storedName));
  try {
    if (fs.existsSync(full)) fs.unlinkSync(full);
  } catch (e) {}
}

function serveStatic(req, res, pathname) {
  const rel = pathname === '/' ? 'index.html' : decodeURIComponent(pathname).replace(/^\/+/, '');
  const full = path.resolve(ROOT_DIR, rel);
  const allowedWeb = full.startsWith(WEB_DIR + path.sep);
  const allowedData = full.startsWith(UPLOADS_DIR + path.sep) || full === VAULT_FILE;
  const allowedRootIndex = full === path.join(ROOT_DIR, 'index.html');
  if (!allowedWeb && !allowedData && !allowedRootIndex) {
    return sendJson(res, 403, { error: 'Forbidden' });
  }
  if (!fs.existsSync(full) || fs.statSync(full).isDirectory()) {
    return sendJson(res, 404, { error: 'Not found' });
  }
  const mime = getMime(full);
  res.writeHead(200, { 'Content-Type': mime });
  fs.createReadStream(full).pipe(res);
}

function handleApi(req, res, urlObj) {
  const pathname = urlObj.pathname;
  const method = req.method;

  // Strict read-only enforcement on the web server.
  // Uploads, edits, and deletes are only permitted through EWUVault.exe (PC app).
  if (method !== 'GET' && method !== 'HEAD') {
    return sendJson(res, 403, {
      error: 'Read-only web portal. Use EWUVault.exe on PC to upload, edit, or delete files.'
    });
  }

  // GET /api/vault
  if (method === 'GET' && pathname === '/api/vault') {
    const vault = loadVault();
    return sendJson(res, 200, {
      version: vault.version,
      updatedAt: vault.updatedAt,
      semesters: vault.semesters,
      courses: vault.courses,
      files: vault.files,
      serverInfo: {
        mode: 'readonly-web',
        readOnly: true
      }
    });
  }

  // GET /api/stats
  if (method === 'GET' && pathname === '/api/stats') {
    const vault = loadVault();
    const totalBytes = vault.files.reduce((a, f) => a + (Number(f.size) || 0), 0);
    return sendJson(res, 200, {
      semesters: vault.semesters.length,
      courses: vault.courses.length,
      files: vault.files.length,
      totalBytes,
      readOnly: true,
      updatedAt: vault.updatedAt
    });
  }

  // GET /api/files/:id/download or /preview
  const m = /^\/api\/files\/([^/]+)\/(download|preview)$/.exec(pathname);
  if (m && method === 'GET') {
    const id = decodeURIComponent(m[1]);
    const mode = m[2];
    const vault = loadVault();
    const file = vault.files.find((f) => f.id === id);
    if (!file) return sendJson(res, 404, { error: 'File not found' });
    const fullPath = path.join(UPLOADS_DIR, path.basename(file.storedName));
    if (!fs.existsSync(fullPath)) return sendJson(res, 404, { error: 'File missing on disk' });
    const stat = fs.statSync(fullPath);
    const encoded = encodeURIComponent(file.originalName || file.storedName);
    const headers = {
      'Content-Type': getMime(file.originalName, file.mimeType),
      'Content-Length': stat.size
    };
    if (mode === 'download') {
      headers['Content-Disposition'] = `attachment; filename*=UTF-8''${encoded}`;
    } else {
      headers['Content-Disposition'] = `inline; filename*=UTF-8''${encoded}`;
    }
    res.writeHead(200, headers);
    return fs.createReadStream(fullPath).pipe(res);
  }

  sendJson(res, 404, { error: 'API route not found' });
}

ensureStorage();

const server = http.createServer((req, res) => {
  try {
    const urlObj = new URL(req.url, `http://${req.headers.host || HOST}`);
    if (urlObj.pathname.startsWith('/api/')) {
      return handleApi(req, res, urlObj);
    }
    serveStatic(req, res, urlObj.pathname);
  } catch (err) {
    sendJson(res, 500, { error: err.message || 'Internal error' });
  }
});

server.listen(PORT, HOST, () => {
  console.log(`EWU Vault Website running at http://${HOST}:${PORT}`);
  console.log(`Vault data directory: ${DATA_DIR}`);
});
