# EWU Vault — Course Materials Archive & PC Manager

A semester-wise university course materials archive built in the **EWU Grade Companion** Light & Dark theme.

- **Public Web Portal (`web/`) — Read-Only:** Visitors can browse semesters & courses, search, filter by category, preview files inline (PDF, images, audio/video, text/code), and download materials. **All write operations (`POST`/`PUT`/`DELETE`) are blocked with `403 Forbidden` on the HTTP API.**
- **Desktop Manager (`EWUVault.exe`) — Full Admin Access:** Standalone Windows app (~93 KB, zero extra installs) where only you can add/edit/delete semesters & courses, upload files (drag & drop or file picker), rename/move/pin/delete materials, export `.zip` backups, and automatically serve the read-only website at `http://127.0.0.1:3847`.

---

## How to Use

### 1. Manage Files via PC App (`EWUVault.exe`)
Double-click **`EWUVault.exe`**:
- Opens the native desktop manager with full **upload, edit, rename, pin, and delete** access.
- Drag & drop files directly from Windows File Explorer onto the window.
- Automatically starts the **read-only** website at `http://127.0.0.1:3847` (click **Open Website in Browser ↗** or **Open Web App View (Edge)** inside the app).

### 2. Run the Read-Only Website Standalone (`server.js`)
Double-click **`Start-Website.bat`** (or run `node server.js`), then open `http://127.0.0.1:3847`.

---

## Folder Structure

```
EWUVault/
├── EWUVault.exe         # Standalone Windows PC admin app (with built-in read-only server)
├── EWUVault.ico         # Custom app icon
├── Start-Website.bat    # Starts the standalone read-only Node.js website server
├── server.js            # Zero-dependency read-only Node.js API & static server
├── web/                 # Read-only website UI (Light & Dark themes)
│   ├── index.html
│   ├── styles.css
│   ├── app.js
│   └── assets/
│       ├── campus-banner.jpg
│       └── ewu-vault.svg
├── desktop/             # C# WPF source & build script for EWUVault.exe
│   ├── EWUVault.cs
│   ├── build.ps1
│   └── make-icon.ps1
└── data/                # Shared vault metadata & uploaded files
    ├── vault.json
    └── uploads/
```

---

## Rebuild `EWUVault.exe`

```powershell
powershell -ExecutionPolicy Bypass -File .\desktop\build.ps1
```
