// EWU Vault Desktop (.exe) — C# 5 / .NET Framework 4.8 WPF
// Combines a native screenshot-themed PC Manager with a built-in HTTP server
// serving the exact same web/ website and sharing data/vault.json + data/uploads/.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Web;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Microsoft.Win32;

namespace EWUVaultApp
{
    public class VaultData
    {
        public int version { get; set; }
        public string updatedAt { get; set; }
        public List<SemesterItem> semesters { get; set; }
        public List<CourseItem> courses { get; set; }
        public List<FileItem> files { get; set; }

        public VaultData()
        {
            version = 1;
            updatedAt = DateTime.UtcNow.ToString("o");
            semesters = new List<SemesterItem>();
            courses = new List<CourseItem>();
            files = new List<FileItem>();
        }
    }

    public class SemesterItem
    {
        public string id { get; set; }
        public string term { get; set; }
        public int year { get; set; }
        public string label { get; set; }
        public string createdAt { get; set; }
    }

    public class CourseItem
    {
        public string id { get; set; }
        public string semesterId { get; set; }
        public string code { get; set; }
        public string title { get; set; }
        public double credits { get; set; }
        public string section { get; set; }
        public string faculty { get; set; }
        public string createdAt { get; set; }
    }

    public class FileItem
    {
        public string id { get; set; }
        public string semesterId { get; set; }
        public string courseId { get; set; }
        public string title { get; set; }
        public string originalName { get; set; }
        public string storedName { get; set; }
        public string category { get; set; }
        public string mimeType { get; set; }
        public long size { get; set; }
        public string notes { get; set; }
        public bool pinned { get; set; }
        public string uploadedAt { get; set; }
        public string updatedAt { get; set; }
    }

    public static class VaultConstants
    {
        public static readonly string[] Categories = new string[]
        {
            "Lecture Slides",
            "Notes",
            "Lab Manual",
            "Assignment",
            "Past Questions",
            "Textbook / PDF",
            "Other"
        };

        public static readonly string[] Terms = new string[] { "Spring", "Summer", "Fall", "Unknown" };

        public static string FormatSemester(SemesterItem s)
        {
            if (s == null) return "";
            if (string.Equals(s.term, "Unknown", StringComparison.OrdinalIgnoreCase) || s.year <= 0)
                return "Unknown";
            return s.term + " " + s.year;
        }

        public static string Slugify(string text)
        {
            string s = (text ?? "").ToLowerInvariant().Trim();
            var sb = new StringBuilder();
            bool prevDash = false;
            foreach (char ch in s)
            {
                if ((ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9'))
                {
                    sb.Append(ch);
                    prevDash = false;
                }
                else if (!prevDash && sb.Length > 0)
                {
                    sb.Append('-');
                    prevDash = true;
                }
            }
            string res = sb.ToString().Trim('-');
            return string.IsNullOrEmpty(res) ? "item" : res;
        }

        public static string GetSemesterSlug(VaultData v, SemesterItem sem)
        {
            if (sem == null) return "";
            string baseSlug = (string.Equals(sem.term, "Unknown", StringComparison.OrdinalIgnoreCase) || sem.year <= 0)
                ? "unknown"
                : Slugify(sem.term + "-" + sem.year);
            int dupes = v.semesters.Count(s =>
            {
                string b = (string.Equals(s.term, "Unknown", StringComparison.OrdinalIgnoreCase) || s.year <= 0)
                    ? "unknown"
                    : Slugify(s.term + "-" + s.year);
                return b == baseSlug;
            });
            if (dupes > 1 && !string.IsNullOrEmpty(sem.id))
            {
                string tail = sem.id.Length > 6 ? sem.id.Substring(sem.id.Length - 6) : sem.id;
                return baseSlug + "--" + tail.ToLowerInvariant();
            }
            return baseSlug;
        }

        public static string GetCourseSlug(VaultData v, CourseItem crs)
        {
            if (crs == null) return "";
            string baseSlug = Slugify(string.IsNullOrEmpty(crs.code) ? crs.title : crs.code);
            int dupes = v.courses.Count(c =>
                c.semesterId == crs.semesterId &&
                Slugify(string.IsNullOrEmpty(c.code) ? c.title : c.code) == baseSlug);
            if (dupes > 1 && !string.IsNullOrEmpty(crs.id))
            {
                string tail = crs.id.Length > 6 ? crs.id.Substring(crs.id.Length - 6) : crs.id;
                return baseSlug + "--" + tail.ToLowerInvariant();
            }
            return baseSlug;
        }

        public static string GetSemesterUrl(VaultData v, SemesterItem sem)
        {
            return GitSyncManager.LiveSiteUrl + "#/semester/" + GetSemesterSlug(v, sem);
        }

        public static string GetCourseUrl(VaultData v, CourseItem crs)
        {
            var sem = v.semesters.FirstOrDefault(s => s.id == crs.semesterId);
            return GitSyncManager.LiveSiteUrl + "#/semester/" + GetSemesterSlug(v, sem) + "/" + GetCourseSlug(v, crs);
        }

        public static string GetFileUrl(VaultData v, FileItem file)
        {
            var sem = v.semesters.FirstOrDefault(s => s.id == file.semesterId);
            var crs = v.courses.FirstOrDefault(c => c.id == file.courseId);
            return GitSyncManager.LiveSiteUrl + "#/semester/" + GetSemesterSlug(v, sem) + "/" + GetCourseSlug(v, crs) + "/" + Uri.EscapeDataString(file.id);
        }

        public static int TermOrder(string term)
        {
            if (term == "Fall") return 3;
            if (term == "Summer") return 2;
            if (term == "Spring") return 1;
            return 0;
        }

        public static string FormatBytes(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            if (bytes < 1024 * 1024) return (bytes / 1024.0).ToString("0.0") + " KB";
            if (bytes < 1024L * 1024L * 1024L) return (bytes / (1024.0 * 1024.0)).ToString("0.00") + " MB";
            return (bytes / (1024.0 * 1024.0 * 1024.0)).ToString("0.00") + " GB";
        }

        public static string GetMimeType(string filename, string fallback)
        {
            string ext = (System.IO.Path.GetExtension(filename ?? "") ?? "").ToLowerInvariant();
            switch (ext)
            {
                case ".html": return "text/html; charset=utf-8";
                case ".css": return "text/css; charset=utf-8";
                case ".js": return "application/javascript; charset=utf-8";
                case ".json": return "application/json; charset=utf-8";
                case ".svg": return "image/svg+xml";
                case ".png": return "image/png";
                case ".jpg":
                case ".jpeg": return "image/jpeg";
                case ".gif": return "image/gif";
                case ".webp": return "image/webp";
                case ".bmp": return "image/bmp";
                case ".ico": return "image/x-icon";
                case ".pdf": return "application/pdf";
                case ".txt":
                case ".md":
                case ".log":
                case ".c":
                case ".cpp":
                case ".h":
                case ".py":
                case ".java":
                case ".sql":
                case ".cs": return "text/plain; charset=utf-8";
                case ".csv": return "text/csv; charset=utf-8";
                case ".xml": return "application/xml; charset=utf-8";
                case ".doc": return "application/msword";
                case ".docx": return "application/vnd.openxmlformats-officedocument.wordprocessingml.document";
                case ".ppt": return "application/vnd.ms-powerpoint";
                case ".pptx": return "application/vnd.openxmlformats-officedocument.presentationml.presentation";
                case ".xls": return "application/vnd.ms-excel";
                case ".xlsx": return "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
                case ".zip": return "application/zip";
                case ".mp4": return "video/mp4";
                case ".webm": return "video/webm";
                case ".mp3": return "audio/mpeg";
                case ".wav": return "audio/wav";
                default: return string.IsNullOrEmpty(fallback) ? "application/octet-stream" : fallback;
            }
        }

        public static string SafeExt(string filename)
        {
            string ext = (System.IO.Path.GetExtension(filename ?? "") ?? "").ToLowerInvariant();
            if (ext.Length > 1 && ext.Length <= 10)
            {
                bool ok = true;
                for (int i = 1; i < ext.Length; i++)
                {
                    char c = ext[i];
                    if (!((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9'))) { ok = false; break; }
                }
                if (ok) return ext;
            }
            return "";
        }

        public static string GenId(string prefix)
        {
            return prefix + "_" + DateTime.UtcNow.Ticks.ToString("x") + "_" + Guid.NewGuid().ToString("N").Substring(0, 6);
        }
    }

    public class VaultStore
    {
        private readonly object _lock = new object();
        private readonly JavaScriptSerializer _json;

        public string RootDir { get; private set; }
        public string WebDir { get; private set; }
        public string DataDir { get; private set; }
        public string UploadsDir { get; private set; }
        public string VaultFile { get; private set; }

        public event Action VaultChanged;
        public event Action<string> ChangeCommitted;

        public VaultStore(string rootDir)
        {
            RootDir = rootDir;
            WebDir = System.IO.Path.Combine(rootDir, "web");
            DataDir = System.IO.Path.Combine(rootDir, "data");
            UploadsDir = System.IO.Path.Combine(DataDir, "uploads");
            VaultFile = System.IO.Path.Combine(DataDir, "vault.json");
            _json = new JavaScriptSerializer();
            _json.MaxJsonLength = int.MaxValue;
            EnsureStorage();
        }

        private void RaiseChanged()
        {
            RaiseChanged("Updated vault");
        }

        private void RaiseChanged(string summary)
        {
            var handler = VaultChanged;
            if (handler != null) handler();
            var cHandler = ChangeCommitted;
            if (cHandler != null) cHandler(summary);
        }

        public void EnsureStorage()
        {
            lock (_lock)
            {
                if (!Directory.Exists(UploadsDir)) Directory.CreateDirectory(UploadsDir);
                if (!File.Exists(VaultFile))
                {
                    string now = DateTime.UtcNow.ToString("o");
                    string semId = "sem_fall_2026";
                    string c1 = "crs_cse103";
                    string c2 = "crs_mat101";
                    string f1 = "fil_welcome_notes";
                    string f2 = "fil_formula_sheet";

                    string note1 = "# CSE103 - Structured Programming\n\n## Week 01 Lecture Outline\n- Introduction to C programming & compilers\n- Variables, data types, and format specifiers\n- Flowcharts and pseudocode\n- Conditional statements (if / else / switch)\n";
                    string note2 = "MAT101 - Differential & Integral Calculus\n=========================================\n\nQuick Formula Sheet (Sample)\n- d/dx (x^n) = n * x^(n-1)\n- d/dx (sin x) = cos x\n- d/dx (cos x) = -sin x\n- d/dx (e^x) = e^x\n- d/dx (ln x) = 1/x\n";

                    File.WriteAllText(System.IO.Path.Combine(UploadsDir, f1 + ".md"), note1, Encoding.UTF8);
                    File.WriteAllText(System.IO.Path.Combine(UploadsDir, f2 + ".txt"), note2, Encoding.UTF8);

                    VaultData seed = new VaultData();
                    seed.updatedAt = now;
                    seed.semesters.Add(new SemesterItem { id = semId, term = "Fall", year = 2026, label = "Sample Semester", createdAt = now });
                    seed.courses.Add(new CourseItem { id = c1, semesterId = semId, code = "CSE103", title = "Structured Programming", credits = 3, section = "Sec 01", faculty = "Sample Faculty", createdAt = now });
                    seed.courses.Add(new CourseItem { id = c2, semesterId = semId, code = "MAT101", title = "Differential Calculus", credits = 3, section = "Sec 02", faculty = "Sample Faculty", createdAt = now });
                    seed.files.Add(new FileItem
                    {
                        id = f1, semesterId = semId, courseId = c1,
                        title = "Week 01 - C Basics & Flowcharts", originalName = "CSE103_Week01_Notes.md",
                        storedName = f1 + ".md", category = "Notes", mimeType = "text/plain; charset=utf-8",
                        size = Encoding.UTF8.GetByteCount(note1), notes = "Sample note - edit or delete anytime.",
                        pinned = true, uploadedAt = now, updatedAt = now
                    });
                    seed.files.Add(new FileItem
                    {
                        id = f2, semesterId = semId, courseId = c2,
                        title = "Derivative Formula Sheet", originalName = "MAT101_Formula_Sheet.txt",
                        storedName = f2 + ".txt", category = "Past Questions", mimeType = "text/plain; charset=utf-8",
                        size = Encoding.UTF8.GetByteCount(note2), notes = "Quick reference for Midterm.",
                        pinned = false, uploadedAt = now, updatedAt = now
                    });
                    SaveUnsafe(seed);
                }
            }
        }

        public VaultData Load()
        {
            lock (_lock)
            {
                EnsureStorage();
                try
                {
                    string raw = File.ReadAllText(VaultFile, Encoding.UTF8);
                    VaultData data = _json.Deserialize<VaultData>(raw);
                    if (data == null) return new VaultData();
                    if (data.semesters == null) data.semesters = new List<SemesterItem>();
                    if (data.courses == null) data.courses = new List<CourseItem>();
                    if (data.files == null) data.files = new List<FileItem>();
                    return data;
                }
                catch
                {
                    return new VaultData();
                }
            }
        }

        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

        private void SaveUnsafe(VaultData data)
        {
            if (!Directory.Exists(DataDir)) Directory.CreateDirectory(DataDir);
            data.updatedAt = DateTime.UtcNow.ToString("o");
            string text = _json.Serialize(data);
            string tmp = VaultFile + ".tmp";
            File.WriteAllText(tmp, text, Utf8NoBom);
            if (File.Exists(VaultFile)) File.Delete(VaultFile);
            File.Move(tmp, VaultFile);
        }

        public void DeleteDiskFile(string storedName)
        {
            if (string.IsNullOrEmpty(storedName)) return;
            try
            {
                string full = System.IO.Path.Combine(UploadsDir, System.IO.Path.GetFileName(storedName));
                if (File.Exists(full)) File.Delete(full);
            }
            catch { }
        }

        public SemesterItem AddSemester(string term, int year, string label)
        {
            SemesterItem item;
            lock (_lock)
            {
                VaultData v = Load();
                string cleanTerm = string.IsNullOrWhiteSpace(term) ? "Fall" : term.Trim();
                bool isUnknown = string.Equals(cleanTerm, "Unknown", StringComparison.OrdinalIgnoreCase);
                item = new SemesterItem
                {
                    id = isUnknown && !v.semesters.Any(s => string.Equals(s.term, "Unknown", StringComparison.OrdinalIgnoreCase))
                        ? "sem_unknown"
                        : VaultConstants.GenId("sem"),
                    term = cleanTerm,
                    year = isUnknown ? 0 : (year > 1999 && year < 2200 ? year : DateTime.Now.Year),
                    label = (label ?? "").Trim(),
                    createdAt = DateTime.UtcNow.ToString("o")
                };
                v.semesters.Add(item);
                SaveUnsafe(v);
            }
            RaiseChanged();
            return item;
        }

        public SemesterItem UpdateSemester(string id, string term, int? year, string label)
        {
            SemesterItem item;
            lock (_lock)
            {
                VaultData v = Load();
                item = v.semesters.FirstOrDefault(s => s.id == id);
                if (item == null) return null;
                if (!string.IsNullOrWhiteSpace(term)) item.term = term.Trim();
                bool isUnknown = string.Equals(item.term, "Unknown", StringComparison.OrdinalIgnoreCase);
                if (isUnknown) item.year = 0;
                else if (year.HasValue && year.Value > 1999 && year.Value < 2200) item.year = year.Value;
                if (label != null) item.label = label.Trim();
                SaveUnsafe(v);
            }
            RaiseChanged();
            return item;
        }

        public bool DeleteSemester(string id)
        {
            bool ok = false;
            lock (_lock)
            {
                VaultData v = Load();
                int idx = v.semesters.FindIndex(s => s.id == id);
                if (idx >= 0)
                {
                    var remFiles = v.files.Where(f => f.semesterId == id).ToList();
                    foreach (var f in remFiles) DeleteDiskFile(f.storedName);
                    v.semesters.RemoveAt(idx);
                    v.courses.RemoveAll(c => c.semesterId == id);
                    v.files.RemoveAll(f => f.semesterId == id);
                    SaveUnsafe(v);
                    ok = true;
                }
            }
            if (ok) RaiseChanged();
            return ok;
        }

        public CourseItem AddCourse(string semesterId, string code, string title, double credits, string section, string faculty)
        {
            CourseItem item;
            lock (_lock)
            {
                VaultData v = Load();
                if (!v.semesters.Any(s => s.id == semesterId)) return null;
                item = new CourseItem
                {
                    id = VaultConstants.GenId("crs"),
                    semesterId = semesterId,
                    code = (code ?? "").Trim().ToUpperInvariant(),
                    title = (title ?? "").Trim(),
                    credits = credits,
                    section = (section ?? "").Trim(),
                    faculty = (faculty ?? "").Trim(),
                    createdAt = DateTime.UtcNow.ToString("o")
                };
                v.courses.Add(item);
                SaveUnsafe(v);
            }
            RaiseChanged();
            return item;
        }

        public CourseItem UpdateCourse(string id, string semesterId, string code, string title, double? credits, string section, string faculty)
        {
            CourseItem item;
            lock (_lock)
            {
                VaultData v = Load();
                item = v.courses.FirstOrDefault(c => c.id == id);
                if (item == null) return null;
                if (!string.IsNullOrEmpty(semesterId) && v.semesters.Any(s => s.id == semesterId)) item.semesterId = semesterId;
                if (!string.IsNullOrWhiteSpace(code)) item.code = code.Trim().ToUpperInvariant();
                if (!string.IsNullOrWhiteSpace(title)) item.title = title.Trim();
                if (credits.HasValue) item.credits = credits.Value;
                if (section != null) item.section = section.Trim();
                if (faculty != null) item.faculty = faculty.Trim();
                SaveUnsafe(v);
            }
            RaiseChanged();
            return item;
        }

        public bool DeleteCourse(string id)
        {
            bool ok = false;
            lock (_lock)
            {
                VaultData v = Load();
                int idx = v.courses.FindIndex(c => c.id == id);
                if (idx >= 0)
                {
                    var remFiles = v.files.Where(f => f.courseId == id).ToList();
                    foreach (var f in remFiles) DeleteDiskFile(f.storedName);
                    v.courses.RemoveAt(idx);
                    v.files.RemoveAll(f => f.courseId == id);
                    SaveUnsafe(v);
                    ok = true;
                }
            }
            if (ok) RaiseChanged();
            return ok;
        }

        public FileItem AddFileFromPath(string sourcePath, string semesterId, string courseId, string category, string title, string notes, bool pinned)
        {
            if (!File.Exists(sourcePath)) throw new FileNotFoundException("Source file not found", sourcePath);
            string origName = System.IO.Path.GetFileName(sourcePath);
            string id = VaultConstants.GenId("fil");
            string storedName = id + VaultConstants.SafeExt(origName);
            string destPath = System.IO.Path.Combine(UploadsDir, storedName);
            File.Copy(sourcePath, destPath, true);
            long size = new FileInfo(destPath).Length;

            FileItem item;
            lock (_lock)
            {
                VaultData v = Load();
                string now = DateTime.UtcNow.ToString("o");
                string resolvedTitle = string.IsNullOrWhiteSpace(title) ? System.IO.Path.GetFileNameWithoutExtension(origName) : title.Trim();
                item = new FileItem
                {
                    id = id,
                    semesterId = semesterId,
                    courseId = courseId,
                    title = resolvedTitle,
                    originalName = origName,
                    storedName = storedName,
                    category = string.IsNullOrWhiteSpace(category) ? "Other" : category.Trim(),
                    mimeType = VaultConstants.GetMimeType(origName, null),
                    size = size,
                    notes = (notes ?? "").Trim(),
                    pinned = pinned,
                    uploadedAt = now,
                    updatedAt = now
                };
                v.files.Add(item);
                SaveUnsafe(v);
            }
            RaiseChanged();
            return item;
        }

        public FileItem AddFileFromStream(Stream input, string originalName, string mimeType, string semesterId, string courseId, string category, string title, string notes, bool pinned)
        {
            EnsureStorage();
            string cleanName = System.IO.Path.GetFileName(string.IsNullOrWhiteSpace(originalName) ? "upload.bin" : originalName);
            string id = VaultConstants.GenId("fil");
            string storedName = id + VaultConstants.SafeExt(cleanName);
            string destPath = System.IO.Path.Combine(UploadsDir, storedName);
            long size = 0;

            using (var fs = File.Create(destPath))
            {
                byte[] buffer = new byte[65536];
                int read;
                while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    fs.Write(buffer, 0, read);
                    size += read;
                }
            }

            FileItem item;
            lock (_lock)
            {
                VaultData v = Load();
                if (!v.semesters.Any(s => s.id == semesterId) || !v.courses.Any(c => c.id == courseId))
                {
                    DeleteDiskFile(storedName);
                    return null;
                }
                string now = DateTime.UtcNow.ToString("o");
                string resolvedTitle = string.IsNullOrWhiteSpace(title) ? System.IO.Path.GetFileNameWithoutExtension(cleanName) : title.Trim();
                item = new FileItem
                {
                    id = id,
                    semesterId = semesterId,
                    courseId = courseId,
                    title = resolvedTitle,
                    originalName = cleanName,
                    storedName = storedName,
                    category = string.IsNullOrWhiteSpace(category) ? "Other" : category.Trim(),
                    mimeType = VaultConstants.GetMimeType(cleanName, mimeType),
                    size = size,
                    notes = (notes ?? "").Trim(),
                    pinned = pinned,
                    uploadedAt = now,
                    updatedAt = now
                };
                v.files.Add(item);
                SaveUnsafe(v);
            }
            RaiseChanged();
            return item;
        }

        public FileItem UpdateFile(string id, string title, string originalName, string semesterId, string courseId, string category, string notes, bool? pinned)
        {
            FileItem item;
            lock (_lock)
            {
                VaultData v = Load();
                item = v.files.FirstOrDefault(f => f.id == id);
                if (item == null) return null;
                if (title != null && title.Trim().Length > 0) item.title = title.Trim();
                if (originalName != null && originalName.Trim().Length > 0)
                {
                    string clean = System.IO.Path.GetFileName(originalName.Trim());
                    if (!string.IsNullOrEmpty(clean))
                    {
                        item.originalName = clean;
                        item.mimeType = VaultConstants.GetMimeType(clean, item.mimeType);
                    }
                }
                if (!string.IsNullOrEmpty(semesterId) && v.semesters.Any(s => s.id == semesterId)) item.semesterId = semesterId;
                if (!string.IsNullOrEmpty(courseId) && v.courses.Any(c => c.id == courseId)) item.courseId = courseId;
                if (!string.IsNullOrWhiteSpace(category)) item.category = category.Trim();
                if (notes != null) item.notes = notes.Trim();
                if (pinned.HasValue) item.pinned = pinned.Value;
                item.updatedAt = DateTime.UtcNow.ToString("o");
                SaveUnsafe(v);
            }
            RaiseChanged();
            return item;
        }

        public bool DeleteFile(string id)
        {
            bool ok = false;
            lock (_lock)
            {
                VaultData v = Load();
                int idx = v.files.FindIndex(f => f.id == id);
                if (idx >= 0)
                {
                    FileItem rem = v.files[idx];
                    DeleteDiskFile(rem.storedName);
                    v.files.RemoveAt(idx);
                    SaveUnsafe(v);
                    ok = true;
                }
            }
            if (ok) RaiseChanged();
            return ok;
        }

        public string GetFullFilePath(FileItem file)
        {
            return System.IO.Path.Combine(UploadsDir, System.IO.Path.GetFileName(file.storedName));
        }

        public void ExportZipBackup(string zipPath)
        {
            lock (_lock)
            {
                if (File.Exists(zipPath)) File.Delete(zipPath);
                ZipFile.CreateFromDirectory(DataDir, zipPath, CompressionLevel.Optimal, false);
            }
        }
    }

    public class VaultHttpServer
    {
        private readonly VaultStore _store;
        private readonly JavaScriptSerializer _json;
        private TcpListener _listener;
        private Thread _thread;
        private volatile bool _running;

        public int Port { get; private set; }
        public string BaseUrl { get; private set; }
        public bool IsOwningServer { get; private set; }
        public string StatusMessage { get; private set; }

        public VaultHttpServer(VaultStore store)
        {
            _store = store;
            _json = new JavaScriptSerializer();
            _json.MaxJsonLength = int.MaxValue;
        }

        public bool Start()
        {
            int[] preferredPorts = new int[] { 3847, 3848, 3849, 3850, 0 };
            foreach (int p in preferredPorts)
            {
                int portToTry = p == 0 ? GetFreePort() : p;
                if (portToTry <= 0) continue;

                if (p == 3847 && ProbeExistingServer(portToTry))
                {
                    Port = portToTry;
                    BaseUrl = "http://127.0.0.1:" + Port;
                    IsOwningServer = false;
                    StatusMessage = "Linked to running server at " + BaseUrl;
                    return true;
                }

                try
                {
                    var listener = new TcpListener(IPAddress.Loopback, portToTry);
                    listener.Start();
                    _listener = listener;
                    Port = portToTry;
                    BaseUrl = "http://127.0.0.1:" + Port;
                    IsOwningServer = true;
                    _running = true;
                    _thread = new Thread(ListenLoop);
                    _thread.IsBackground = true;
                    _thread.Start();
                    StatusMessage = "Live on " + BaseUrl;
                    return true;
                }
                catch { }
            }
            StatusMessage = "Local server unavailable (desktop mode only)";
            return false;
        }

        private int GetFreePort()
        {
            try
            {
                TcpListener l = new TcpListener(IPAddress.Loopback, 0);
                l.Start();
                int port = ((IPEndPoint)l.LocalEndpoint).Port;
                l.Stop();
                return port;
            }
            catch { return 0; }
        }

        private bool ProbeExistingServer(int port)
        {
            try
            {
                var req = (HttpWebRequest)WebRequest.Create("http://127.0.0.1:" + port + "/api/stats");
                req.Timeout = 450;
                using (var resp = (HttpWebResponse)req.GetResponse())
                {
                    return resp.StatusCode == HttpStatusCode.OK;
                }
            }
            catch { return false; }
        }

        public void Stop()
        {
            _running = false;
            try
            {
                if (_listener != null) _listener.Stop();
            }
            catch { }
        }

        private void ListenLoop()
        {
            while (_running)
            {
                try
                {
                    TcpClient client = _listener.AcceptTcpClient();
                    ThreadPool.QueueUserWorkItem(_ => HandleClient(client));
                }
                catch
                {
                    if (!_running) break;
                }
            }
        }

        private string ReasonPhrase(int status)
        {
            switch (status)
            {
                case 200: return "OK";
                case 201: return "Created";
                case 400: return "Bad Request";
                case 403: return "Forbidden";
                case 404: return "Not Found";
                default: return "Internal Server Error";
            }
        }

        private void WriteHeaders(Stream ns, int status, string contentType, long contentLength, string extraHeaders)
        {
            var sb = new StringBuilder();
            sb.AppendFormat("HTTP/1.1 {0} {1}\r\n", status, ReasonPhrase(status));
            sb.AppendFormat("Content-Type: {0}\r\n", contentType);
            sb.AppendFormat("Content-Length: {0}\r\n", contentLength);
            sb.Append("Connection: close\r\n");
            if (!string.IsNullOrEmpty(extraHeaders)) sb.Append(extraHeaders);
            sb.Append("\r\n");
            byte[] hdr = Encoding.ASCII.GetBytes(sb.ToString());
            ns.Write(hdr, 0, hdr.Length);
        }

        private void SendJson(Stream ns, int status, object obj)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(_json.Serialize(obj));
            WriteHeaders(ns, status, "application/json; charset=utf-8", bytes.Length, "Cache-Control: no-store\r\n");
            ns.Write(bytes, 0, bytes.Length);
            ns.Flush();
        }

        private byte[] ReadExactBody(Stream ns, byte[] leftover, int leftoverOffset, int leftoverCount, long contentLength)
        {
            if (contentLength <= 0) return new byte[0];
            using (var ms = new MemoryStream())
            {
                int take = (int)Math.Min(leftoverCount, contentLength);
                if (take > 0) ms.Write(leftover, leftoverOffset, take);
                long remaining = contentLength - take;
                byte[] buf = new byte[16384];
                while (remaining > 0)
                {
                    int read = ns.Read(buf, 0, (int)Math.Min(buf.Length, remaining));
                    if (read <= 0) break;
                    ms.Write(buf, 0, read);
                    remaining -= read;
                }
                return ms.ToArray();
            }
        }

        private Dictionary<string, object> ReadJsonMap(Stream ns, byte[] leftover, int loOff, int loCnt, long contentLength)
        {
            byte[] bodyBytes = ReadExactBody(ns, leftover, loOff, loCnt, contentLength);
            if (bodyBytes.Length == 0) return new Dictionary<string, object>();
            string body = Encoding.UTF8.GetString(bodyBytes);
            if (string.IsNullOrWhiteSpace(body)) return new Dictionary<string, object>();
            return _json.Deserialize<Dictionary<string, object>>(body) ?? new Dictionary<string, object>();
        }

        private string GetStr(Dictionary<string, object> map, string key)
        {
            object val;
            if (map.TryGetValue(key, out val) && val != null) return val.ToString();
            return null;
        }

        private void HandleClient(TcpClient client)
        {
            using (client)
            {
                try
                {
                    client.ReceiveTimeout = 30000;
                    client.SendTimeout = 30000;
                    NetworkStream ns = client.GetStream();

                    // Read HTTP header block up to \r\n\r\n
                    byte[] headerBuf = new byte[65536];
                    int totalRead = 0;
                    int headerEnd = -1;
                    while (totalRead < headerBuf.Length)
                    {
                        int r = ns.Read(headerBuf, totalRead, headerBuf.Length - totalRead);
                        if (r <= 0) break;
                        totalRead += r;
                        for (int i = 0; i <= totalRead - 4; i++)
                        {
                            if (headerBuf[i] == 13 && headerBuf[i + 1] == 10 && headerBuf[i + 2] == 13 && headerBuf[i + 3] == 10)
                            {
                                headerEnd = i + 4;
                                break;
                            }
                        }
                        if (headerEnd != -1) break;
                    }
                    if (headerEnd == -1) return;

                    string headerText = Encoding.ASCII.GetString(headerBuf, 0, headerEnd - 4);
                    string[] lines = headerText.Split(new string[] { "\r\n" }, StringSplitOptions.None);
                    if (lines.Length == 0) return;
                    string[] reqLine = lines[0].Split(' ');
                    if (reqLine.Length < 2) return;

                    string method = reqLine[0].ToUpperInvariant();
                    string rawTarget = reqLine[1];
                    string path = rawTarget;
                    string query = "";
                    int qIdx = rawTarget.IndexOf('?');
                    if (qIdx >= 0)
                    {
                        path = rawTarget.Substring(0, qIdx);
                        query = rawTarget.Substring(qIdx + 1);
                    }
                    path = Uri.UnescapeDataString(path);

                    long contentLength = 0;
                    for (int i = 1; i < lines.Length; i++)
                    {
                        int colon = lines[i].IndexOf(':');
                        if (colon > 0)
                        {
                            string hn = lines[i].Substring(0, colon).Trim().ToLowerInvariant();
                            string hv = lines[i].Substring(colon + 1).Trim();
                            if (hn == "content-length") long.TryParse(hv, out contentLength);
                        }
                    }

                    int loOff = headerEnd;
                    int loCnt = totalRead - headerEnd;

                    if (path.StartsWith("/api/"))
                    {
                        HandleApi(ns, method, path, query, headerBuf, loOff, loCnt, contentLength);
                        return;
                    }
                    ServeStatic(ns, path);
                }
                catch { }
            }
        }

        private void ServeStatic(Stream ns, string urlPath)
        {
            string rel = urlPath == "/" ? "index.html" : urlPath.TrimStart('/');
            string full = System.IO.Path.GetFullPath(System.IO.Path.Combine(_store.RootDir, rel.Replace('/', System.IO.Path.DirectorySeparatorChar)));
            string rootFull = System.IO.Path.GetFullPath(_store.RootDir);
            string webRoot = System.IO.Path.GetFullPath(_store.WebDir);
            string uploadsRoot = System.IO.Path.GetFullPath(_store.UploadsDir);
            string vaultJson = System.IO.Path.GetFullPath(_store.VaultFile);
            string rootIndex = System.IO.Path.GetFullPath(System.IO.Path.Combine(rootFull, "index.html"));

            bool allowed = full.StartsWith(webRoot, StringComparison.OrdinalIgnoreCase)
                || full.StartsWith(uploadsRoot, StringComparison.OrdinalIgnoreCase)
                || string.Equals(full, vaultJson, StringComparison.OrdinalIgnoreCase)
                || string.Equals(full, rootIndex, StringComparison.OrdinalIgnoreCase);

            if (!allowed || !File.Exists(full))
            {
                SendJson(ns, 404, new { error = "Not found" });
                return;
            }
            FileInfo fi = new FileInfo(full);
            WriteHeaders(ns, 200, VaultConstants.GetMimeType(full, null), fi.Length, null);
            using (var fs = File.OpenRead(full))
            {
                fs.CopyTo(ns);
            }
            ns.Flush();
        }

        private void HandleApi(Stream ns, string method, string path, string query, byte[] leftover, int loOff, int loCnt, long contentLength)
        {
            // Strict read-only enforcement on the HTTP API.
            // Uploads, edits, and deletes are only permitted inside the native EWUVault.exe GUI.
            if (method != "GET" && method != "HEAD")
            {
                SendJson(ns, 403, new { error = "Read-only web portal. Use EWUVault.exe on PC to upload, edit, or delete files." });
                return;
            }

            if (method == "GET" && path == "/api/vault")
            {
                var v = _store.Load();
                SendJson(ns, 200, new
                {
                    version = v.version,
                    updatedAt = v.updatedAt,
                    semesters = v.semesters,
                    courses = v.courses,
                    files = v.files,
                    serverInfo = new
                    {
                        mode = "readonly-web",
                        readOnly = true
                    }
                });
                return;
            }

            if (method == "GET" && path == "/api/stats")
            {
                var v = _store.Load();
                SendJson(ns, 200, new
                {
                    semesters = v.semesters.Count,
                    courses = v.courses.Count,
                    files = v.files.Count,
                    totalBytes = v.files.Sum(f => f.size),
                    readOnly = true,
                    updatedAt = v.updatedAt
                });
                return;
            }

            if (path.StartsWith("/api/files/"))
            {
                string rest = path.Substring("/api/files/".Length);
                string[] parts = rest.Split('/');
                string id = parts[0];

                if (parts.Length == 2 && (parts[1] == "download" || parts[1] == "preview") && method == "GET")
                {
                    var v = _store.Load();
                    var f = v.files.FirstOrDefault(x => x.id == id);
                    if (f == null) { SendJson(ns, 404, new { error = "File not found" }); return; }
                    string full = _store.GetFullFilePath(f);
                    if (!File.Exists(full)) { SendJson(ns, 404, new { error = "File missing on disk" }); return; }
                    string encoded = Uri.EscapeDataString(f.originalName ?? f.storedName);
                    string disp = (parts[1] == "download" ? "attachment" : "inline") + "; filename*=UTF-8''" + encoded;
                    FileInfo fi = new FileInfo(full);
                    WriteHeaders(ns, 200, VaultConstants.GetMimeType(f.originalName, f.mimeType), fi.Length, "Content-Disposition: " + disp + "\r\n");
                    using (var fs = File.OpenRead(full))
                    {
                        fs.CopyTo(ns);
                    }
                    ns.Flush();
                    return;
                }
            }

            SendJson(ns, 404, new { error = "API route not found" });
        }
    }

    // =====================================================================
    // Automatic GitHub Sync Manager (pushes data/ changes silently on edit)
    // =====================================================================
    public class GitSyncManager
    {
        public const string LiveSiteUrl = "https://arafat-anowar.github.io/EWUVault/";

        private readonly VaultStore _store;
        private readonly object _lock = new object();
        private readonly string _settingsFile;
        private bool _pushInProgress;
        private bool _pushQueued;
        private string _pendingReason = "Updated vault";
        private Timer _debounceTimer;

        public bool AutoPushEnabled { get; set; }
        public string StatusText { get; private set; }
        public string LastError { get; private set; }
        public bool IsError { get; private set; }

        public event Action StatusChanged;

        public GitSyncManager(VaultStore store)
        {
            _store = store;
            _settingsFile = System.IO.Path.Combine(_store.DataDir, "desktop-autopush.txt");
            AutoPushEnabled = true;
            try
            {
                if (File.Exists(_settingsFile) && File.ReadAllText(_settingsFile).Trim() == "0")
                    AutoPushEnabled = false;
            }
            catch { }
            StatusText = AutoPushEnabled ? "GitHub auto-push ready" : "Auto-push paused";
            _store.ChangeCommitted += OnVaultChanged;
        }

        public void SetAutoPush(bool enabled)
        {
            AutoPushEnabled = enabled;
            try
            {
                if (!Directory.Exists(_store.DataDir)) Directory.CreateDirectory(_store.DataDir);
                File.WriteAllText(_settingsFile, enabled ? "1" : "0");
            }
            catch { }
            SetStatus(enabled ? "GitHub auto-push ready" : "Auto-push paused", false, null);
        }

        private void OnVaultChanged(string reason)
        {
            if (!AutoPushEnabled)
            {
                SetStatus("Changes saved locally (auto-push off)", false, null);
                return;
            }
            SchedulePush(reason);
        }

        public void SchedulePush(string reason)
        {
            lock (_lock)
            {
                _pendingReason = string.IsNullOrWhiteSpace(reason) ? "Updated vault" : reason;
                if (_debounceTimer != null) _debounceTimer.Dispose();
                _debounceTimer = new Timer(_ => StartPush(_pendingReason), null, 1200, Timeout.Infinite);
            }
            SetStatus("Queued push to GitHub...", false, null);
        }

        public void PushNow(string reason)
        {
            StartPush(string.IsNullOrWhiteSpace(reason) ? "Manual sync" : reason);
        }

        private void StartPush(string reason)
        {
            lock (_lock)
            {
                if (_pushInProgress)
                {
                    _pushQueued = true;
                    _pendingReason = reason;
                    return;
                }
                _pushInProgress = true;
                _pushQueued = false;
            }

            ThreadPool.QueueUserWorkItem(_ => RunGitSync(reason));
        }

        private void RunGitSync(string reason)
        {
            try
            {
                if (!Directory.Exists(System.IO.Path.Combine(_store.RootDir, ".git")))
                {
                    SetStatus("Git repo not initialized", true, "Run git init / connect remote first.");
                    return;
                }

                SetStatus("Pushing to GitHub...", false, null);

                string errOut;
                int addCode = RunGit("add -A data", out errOut);
                if (addCode != 0)
                {
                    SetStatus("Git add failed", true, errOut);
                    return;
                }

                string diffOut;
                int diffCode = RunGit("diff --cached --quiet", out diffOut);
                if (diffCode != 0)
                {
                    string safeMsg = reason.Replace("\"", "'").Replace("\r", " ").Replace("\n", " ");
                    string commitOut;
                    int commitCode = RunGit("commit -m \"Vault sync: " + safeMsg + "\"", out commitOut);
                    if (commitCode != 0)
                    {
                        SetStatus("Git commit failed", true, commitOut);
                        return;
                    }
                }

                string pushOut;
                int pushCode = RunGit("push origin main", out pushOut);
                if (pushCode != 0)
                {
                    SetStatus("Push failed — click Push Now", true, pushOut);
                    return;
                }

                SetStatus("Synced to GitHub · " + DateTime.Now.ToString("h:mm tt"), false, null);
            }
            catch (Exception ex)
            {
                SetStatus("Sync error — click Push Now", true, ex.Message);
            }
            finally
            {
                bool runAgain = false;
                string nextReason = "Updated vault";
                lock (_lock)
                {
                    _pushInProgress = false;
                    if (_pushQueued)
                    {
                        _pushQueued = false;
                        runAgain = true;
                        nextReason = _pendingReason;
                    }
                }
                if (runAgain) StartPush(nextReason);
            }
        }

        private int RunGit(string args, out string combinedOutput)
        {
            var psi = new ProcessStartInfo("git", args)
            {
                WorkingDirectory = _store.RootDir,
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using (var p = Process.Start(psi))
            {
                string stdout = p.StandardOutput.ReadToEnd();
                string stderr = p.StandardError.ReadToEnd();
                p.WaitForExit();
                combinedOutput = (stdout + "\n" + stderr).Trim();
                return p.ExitCode;
            }
        }

        private void SetStatus(string text, bool isError, string errDetail)
        {
            StatusText = text;
            IsError = isError;
            LastError = errDetail;
            var handler = StatusChanged;
            if (handler != null) handler();
        }
    }

    // =====================================================================
    // Theme Palette (Light & Dark matching uploaded screenshots)
    // =====================================================================
    public class ThemePalette
    {
        public Brush BgPage, BgNav, BgCard, BgCardSubtle, BgInput, BgPill, BgPillPeach, BgBadgeBlue, BgBadgePeach;
        public Brush Border, BorderStrong, BorderPeach;
        public Brush TextPrimary, TextSecondary, TextMuted;
        public Brush AccentPrimary, AccentPrimaryText, AccentBlue, AccentPeachText, AccentPeachHero;
        public Brush Danger, DangerBg, DangerBorder;

        private static Brush B(string hex)
        {
            var c = (Color)ColorConverter.ConvertFromString(hex);
            var b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        public static ThemePalette Light()
        {
            return new ThemePalette
            {
                BgPage = B("#F5F7FB"),
                BgNav = B("#FFFFFF"),
                BgCard = B("#FFFFFF"),
                BgCardSubtle = B("#F7F9FC"),
                BgInput = B("#F6F8FB"),
                BgPill = B("#EEF2F8"),
                BgPillPeach = B("#FDF5EC"),
                BgBadgeBlue = B("#EEF2FA"),
                BgBadgePeach = B("#FBEEE0"),
                Border = B("#E3E8F0"),
                BorderStrong = B("#D0D9E6"),
                BorderPeach = B("#E9D1B5"),
                TextPrimary = B("#1F2B49"),
                TextSecondary = B("#56647D"),
                TextMuted = B("#7F8CA3"),
                AccentPrimary = B("#253357"),
                AccentPrimaryText = B("#FFFFFF"),
                AccentBlue = B("#4666C4"),
                AccentPeachText = B("#A56428"),
                AccentPeachHero = B("#F1BE7B"),
                Danger = B("#C64B56"),
                DangerBg = B("#FDF1F2"),
                DangerBorder = B("#F2CFD3")
            };
        }

        public static ThemePalette Dark()
        {
            return new ThemePalette
            {
                BgPage = B("#111827"),
                BgNav = B("#0E1522"),
                BgCard = B("#192234"),
                BgCardSubtle = B("#141C2C"),
                BgInput = B("#141B2B"),
                BgPill = B("#242F46"),
                BgPillPeach = B("#2A262A"),
                BgBadgeBlue = B("#23304F"),
                BgBadgePeach = B("#362B24"),
                Border = B("#2A354D"),
                BorderStrong = B("#3A4766"),
                BorderPeach = B("#6E5438"),
                TextPrimary = B("#F2F5FB"),
                TextSecondary = B("#AEBBD0"),
                TextMuted = B("#7F8FA8"),
                AccentPrimary = B("#A8B9EB"),
                AccentPrimaryText = B("#131C31"),
                AccentBlue = B("#96ACEC"),
                AccentPeachText = B("#E8BE8C"),
                AccentPeachHero = B("#F2C282"),
                Danger = B("#F0838D"),
                DangerBg = B("#331E26"),
                DangerBorder = B("#6B3641")
            };
        }
    }

    // =====================================================================
    // Main WPF Desktop Window
    // =====================================================================
    public class MainWindow : Window
    {
        private readonly VaultStore _store;
        private readonly VaultHttpServer _server;
        private readonly GitSyncManager _gitSync;
        private bool _isDark = false;
        private ThemePalette _pal;
        private string _searchQuery = "";
        private string _catFilter = "ALL";
        private string _semFilter = "ALL";
        private string _activeCourseId = null;
        private HashSet<string> _expandedCourses = new HashSet<string>();

        private Grid _rootGrid;
        private WrapPanel _semTabsPanel;
        private UniformGrid _heroKpiGrid;
        private StackPanel _contentHost;
        private TextBox _searchBox;
        private ComboBox _catFilterCombo;
        private TextBlock _statusLabel;
        private Ellipse _statusDot;
        private TextBlock _gitStatusBox;
        private bool _suppressFilterEvents = false;
        private string _themeFile;

        public MainWindow(VaultStore store, VaultHttpServer server, GitSyncManager gitSync)
        {
            _store = store;
            _server = server;
            _gitSync = gitSync;
            _themeFile = System.IO.Path.Combine(_store.DataDir, "desktop-theme.txt");
            try
            {
                if (File.Exists(_themeFile) && File.ReadAllText(_themeFile).Trim() == "dark")
                    _isDark = true;
            }
            catch { }

            Title = "EWU Vault — Bento Course Materials Manager";
            Width = 1220;
            Height = 800;
            MinWidth = 900;
            MinHeight = 580;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            FontFamily = new FontFamily("Segoe UI");
            AllowDrop = true;

            try
            {
                string icoPath = System.IO.Path.Combine(_store.RootDir, "EWUVault.ico");
                if (File.Exists(icoPath))
                    Icon = BitmapFrame.Create(new Uri(icoPath, UriKind.Absolute));
            }
            catch { }

            DragOver += (s, e) =>
            {
                e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
                e.Handled = true;
            };
            Drop += (s, e) =>
            {
                if (e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    string[] dropped = e.Data.GetData(DataFormats.FileDrop) as string[];
                    if (dropped != null && dropped.Length > 0)
                    {
                        var filesOnly = dropped.Where(File.Exists).ToArray();
                        if (filesOnly.Length > 0)
                        {
                            string defSem = _semFilter != "ALL" ? _semFilter : null;
                            string defCrs = _activeCourseId;
                            if (!string.IsNullOrEmpty(defCrs))
                            {
                                var cObj = _store.Load().courses.FirstOrDefault(c => c.id == defCrs);
                                if (cObj != null) defSem = cObj.semesterId;
                            }
                            ShowUploadDialog(defSem, defCrs, filesOnly);
                        }
                    }
                }
            };

            _store.VaultChanged += () => Dispatcher.BeginInvoke(new Action(() => RefreshData()));
            _gitSync.StatusChanged += () => Dispatcher.BeginInvoke(new Action(() => UpdateGitStatusUI()));

            RebuildShell();
            RefreshData();
        }

        private void UpdateGitStatusUI()
        {
            if (_statusLabel != null)
            {
                _statusLabel.Text = _gitSync.StatusText;
                _statusLabel.ToolTip = _gitSync.LastError;
            }
            if (_statusDot != null)
                _statusDot.Fill = _gitSync.IsError ? _pal.Danger : _pal.AccentBlue;
            if (_gitStatusBox != null)
            {
                _gitStatusBox.Text = _gitSync.StatusText + (_gitSync.IsError && !string.IsNullOrEmpty(_gitSync.LastError) ? "\n" + _gitSync.LastError : "");
                _gitStatusBox.Foreground = _gitSync.IsError ? _pal.Danger : _pal.TextMuted;
            }
        }

        private List<SemesterItem> GetSortedSemesters(VaultData v)
        {
            return v.semesters
                .OrderBy(s => string.Equals(s.term, "Unknown", StringComparison.OrdinalIgnoreCase) || s.year <= 0 ? 1 : 0)
                .ThenByDescending(s => s.year)
                .ThenByDescending(s => VaultConstants.TermOrder(s.term))
                .ToList();
        }

        private void ToggleTheme()
        {
            _isDark = !_isDark;
            try { File.WriteAllText(_themeFile, _isDark ? "dark" : "light"); } catch { }
            RebuildShell();
            RefreshData();
        }

        private Brush ToneAccent(string code)
        {
            int sum = 0;
            string s = code ?? "";
            for (int i = 0; i < s.Length; i++) sum += s[i];
            int idx = sum % 4;
            if (idx == 1) return _pal.AccentPeachText;
            if (idx == 2) return new SolidColorBrush((Color)ColorConverter.ConvertFromString(_isDark ? "#69D8BD" : "#1D856F"));
            if (idx == 3) return new SolidColorBrush((Color)ColorConverter.ConvertFromString(_isDark ? "#B6A2F8" : "#6A52C8"));
            return _pal.AccentBlue;
        }

        private Brush ToneBg(string code)
        {
            int sum = 0;
            string s = code ?? "";
            for (int i = 0; i < s.Length; i++) sum += s[i];
            int idx = sum % 4;
            if (idx == 1) return _pal.BgBadgePeach;
            if (idx == 2) return new SolidColorBrush((Color)ColorConverter.ConvertFromString(_isDark ? "#1B3332" : "#E6F6F2"));
            if (idx == 3) return new SolidColorBrush((Color)ColorConverter.ConvertFromString(_isDark ? "#282240" : "#F0EDFD"));
            return _pal.BgBadgeBlue;
        }

        private Border MakeRoundedButton(string text, Brush bg, Brush fg, Brush border, Action onClick, double hPad = 14, double height = 34)
        {
            var b = new Border
            {
                Background = bg,
                BorderBrush = border ?? Brushes.Transparent,
                BorderThickness = new Thickness(border != null ? 1 : 0),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(hPad, 0, hPad, 0),
                Height = height,
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center
            };
            b.Child = new TextBlock
            {
                Text = text,
                Foreground = fg,
                FontSize = 12.2,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            b.MouseLeftButtonUp += (s, e) => { e.Handled = true; if (onClick != null) onClick(); };
            b.MouseEnter += (s, e) => { b.Opacity = 0.87; };
            b.MouseLeave += (s, e) => { b.Opacity = 1.0; };
            return b;
        }

        private void RebuildShell()
        {
            _pal = _isDark ? ThemePalette.Dark() : ThemePalette.Light();
            Background = _pal.BgPage;

            _rootGrid = new Grid();
            _rootGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _rootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // 1. TOP NAVBAR
            var nav = new Border
            {
                Background = _pal.BgNav,
                BorderBrush = _pal.Border,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(24, 10, 24, 10)
            };
            var navInner = new Grid { MaxWidth = 1220 };
            navInner.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            navInner.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var brand = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Cursor = Cursors.Hand };
            brand.MouseLeftButtonUp += (s, e) => { _semFilter = "ALL"; _activeCourseId = null; _catFilter = "ALL"; _searchQuery = ""; if (_searchBox != null) _searchBox.Text = ""; RefreshData(); };
            brand.Children.Add(new Border
            {
                Width = 36, Height = 36, CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#233154")),
                Margin = new Thickness(0, 0, 11, 0),
                Child = new TextBlock
                {
                    Text = "EV", Foreground = _pal.AccentPeachHero, FontWeight = FontWeights.ExtraBold,
                    FontSize = 13.5, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
                }
            });
            var brandText = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            brandText.Children.Add(new TextBlock { Text = "EWU Vault Admin", FontWeight = FontWeights.ExtraBold, FontSize = 15, Foreground = _pal.TextPrimary });
            brandText.Children.Add(new TextBlock { Text = "Desktop Manager · Auto-syncs to GitHub Pages", FontSize = 11.2, Foreground = _pal.TextMuted });
            brand.Children.Add(brandText);
            Grid.SetColumn(brand, 0);
            navInner.Children.Add(brand);

            var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var statusPill = new Border
            {
                Background = _pal.BgCardSubtle, BorderBrush = _pal.Border, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(99), Padding = new Thickness(11, 5, 11, 5),
                Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center
            };
            var statusWrap = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _statusDot = new Ellipse { Width = 7, Height = 7, Fill = _gitSync.IsError ? _pal.Danger : _pal.AccentBlue, Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center };
            _statusLabel = new TextBlock { Text = _gitSync.StatusText, FontSize = 11.5, Foreground = _pal.TextSecondary, VerticalAlignment = VerticalAlignment.Center };
            statusWrap.Children.Add(_statusDot);
            statusWrap.Children.Add(_statusLabel);
            statusPill.Child = statusWrap;
            actions.Children.Add(statusPill);

            var themeBtn = new Border
            {
                Width = 34, Height = 34, CornerRadius = new CornerRadius(17),
                Background = _pal.BgCard, BorderBrush = _pal.Border, BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 8, 0), Cursor = Cursors.Hand, ToolTip = "Toggle light / dark theme",
                Child = new TextBlock { Text = _isDark ? "☀" : "◐", FontSize = 14, Foreground = _pal.TextPrimary, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            };
            themeBtn.MouseLeftButtonUp += (s, e) => ToggleTheme();
            actions.Children.Add(themeBtn);

            var pushBtn = MakeRoundedButton("Push Now", _pal.BgPillPeach, _pal.AccentPeachText, _pal.BorderPeach, () => _gitSync.PushNow("Manual sync"), 12, 34);
            pushBtn.Margin = new Thickness(0, 0, 8, 0);
            actions.Children.Add(pushBtn);

            var liveBtn = MakeRoundedButton("Live Site ↗", _pal.BgInput, _pal.TextPrimary, _pal.BorderStrong, () =>
            {
                Process.Start(new ProcessStartInfo(GitSyncManager.LiveSiteUrl) { UseShellExecute = true });
            }, 12, 34);
            liveBtn.Margin = new Thickness(0, 0, 8, 0);
            actions.Children.Add(liveBtn);

            actions.Children.Add(MakeRoundedButton("+ Upload File", _pal.AccentPrimary, _pal.AccentPrimaryText, null, () =>
            {
                string defSem = _semFilter != "ALL" ? _semFilter : null;
                string defCrs = _activeCourseId;
                if (!string.IsNullOrEmpty(defCrs))
                {
                    var co = _store.Load().courses.FirstOrDefault(c => c.id == defCrs);
                    if (co != null) defSem = co.semesterId;
                }
                ShowUploadDialog(defSem, defCrs, null);
            }, 15, 34));

            Grid.SetColumn(actions, 1);
            navInner.Children.Add(actions);
            nav.Child = navInner;
            Grid.SetRow(nav, 0);
            _rootGrid.Children.Add(nav);

            // 2. SCROLL BODY
            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Background = _pal.BgPage };
            var body = new StackPanel();

            // COMPACT HERO BANNER + FLOATING BENTO KPIs
            var hero = new Grid { Height = 148, ClipToBounds = true };
            string bannerPath = System.IO.Path.Combine(_store.WebDir, "assets", "campus-banner.jpg");
            if (File.Exists(bannerPath))
            {
                try
                {
                    hero.Children.Add(new Image
                    {
                        Source = new BitmapImage(new Uri(bannerPath, UriKind.Absolute)),
                        Stretch = Stretch.UniformToFill,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    });
                }
                catch { }
            }
            hero.Children.Add(new Border
            {
                Background = new LinearGradientBrush(
                    Color.FromArgb(236, 20, 29, 54),
                    Color.FromArgb(196, 30, 42, 72), 0)
            });

            var heroGrid = new Grid { MaxWidth = 1220, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(24, 0, 24, 0) };
            heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.3, GridUnitType.Star) });
            heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
            heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var heroLeft = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var eyebrow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
            eyebrow.Children.Add(new Ellipse { Width = 7, Height = 7, Fill = _pal.AccentPeachHero, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center });
            eyebrow.Children.Add(new TextBlock { Text = "MODERN BENTO WORKSPACE · ADMIN APP", FontSize = 10.5, FontWeight = FontWeights.Bold, Foreground = _pal.AccentPeachHero });
            heroLeft.Children.Add(eyebrow);
            var hTitle = new TextBlock { FontSize = 29, FontWeight = FontWeights.ExtraBold, Foreground = Brushes.White, Margin = new Thickness(0, 0, 0, 5) };
            hTitle.Inlines.Add("Course materials, ");
            hTitle.Inlines.Add(new System.Windows.Documents.Run("organized.") { Foreground = _pal.AccentPeachHero });
            heroLeft.Children.Add(hTitle);
            heroLeft.Children.Add(new TextBlock
            {
                Text = "Switch semester tabs, click any course card, or drag & drop files directly from Explorer.",
                FontSize = 13, Foreground = new SolidColorBrush(Color.FromArgb(222, 232, 238, 252))
            });
            Grid.SetColumn(heroLeft, 0);
            heroGrid.Children.Add(heroLeft);

            _heroKpiGrid = new UniformGrid { Columns = 2, Rows = 2, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(_heroKpiGrid, 2);
            heroGrid.Children.Add(_heroKpiGrid);
            hero.Children.Add(heroGrid);
            body.Children.Add(hero);

            // WORKSPACE CONTAINER
            var ws = new StackPanel { MaxWidth = 1220, Margin = new Thickness(24, 18, 24, 34) };

            // STICKY-STYLE SEMESTER TABS & CONTROLS BAR
            var toolbar = MakeCard(new Thickness(10, 8, 10, 8));
            toolbar.CornerRadius = new CornerRadius(14);
            toolbar.Margin = new Thickness(0, 0, 0, 18);
            var tbGrid = new Grid();
            tbGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            tbGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _semTabsPanel = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(_semTabsPanel, 0);
            tbGrid.Children.Add(_semTabsPanel);

            var tbRight = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _searchBox = new TextBox
            {
                Text = _searchQuery, Width = 200, Height = 33, Padding = new Thickness(10, 6, 10, 5),
                Background = _pal.BgInput, Foreground = _pal.TextPrimary,
                BorderBrush = _pal.Border, BorderThickness = new Thickness(1), FontSize = 12.5,
                Margin = new Thickness(8, 0, 8, 0), ToolTip = "Search courses or files"
            };
            _searchBox.TextChanged += (s, e) => { if (!_suppressFilterEvents) { _searchQuery = _searchBox.Text; RefreshData(); } };
            tbRight.Children.Add(_searchBox);

            _catFilterCombo = new ComboBox { Height = 33, Width = 132, FontSize = 12, Margin = new Thickness(0, 0, 8, 0) };
            _catFilterCombo.Items.Add("ALL");
            foreach (var c in VaultConstants.Categories) _catFilterCombo.Items.Add(c);
            _suppressFilterEvents = true;
            _catFilterCombo.SelectedItem = _catFilter;
            _suppressFilterEvents = false;
            _catFilterCombo.SelectionChanged += (s, e) =>
            {
                if (!_suppressFilterEvents && _catFilterCombo.SelectedItem != null)
                {
                    _catFilter = _catFilterCombo.SelectedItem.ToString();
                    RefreshData();
                }
            };
            tbRight.Children.Add(_catFilterCombo);

            tbRight.Children.Add(MakeRoundedButton("+ Semester", _pal.BgInput, _pal.TextPrimary, _pal.BorderStrong, () => ShowSemesterDialog(null), 12, 33));
            Grid.SetColumn(tbRight, 1);
            tbGrid.Children.Add(tbRight);
            toolbar.Child = tbGrid;
            ws.Children.Add(toolbar);

            // MAIN CONTENT HOST (switches cleanly between Bento Overview and Course Files Explorer)
            _contentHost = new StackPanel();
            ws.Children.Add(_contentHost);

            body.Children.Add(ws);
            scroll.Content = body;
            Grid.SetRow(scroll, 1);
            _rootGrid.Children.Add(scroll);
            Content = _rootGrid;
        }

        private Border MakeCard(Thickness pad)
        {
            return new Border
            {
                Background = _pal.BgCard,
                BorderBrush = _pal.Border,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(16),
                Padding = pad,
                Effect = new DropShadowEffect
                {
                    Color = _isDark ? Colors.Black : Color.FromRgb(20, 36, 72),
                    BlurRadius = _isDark ? 22 : 16,
                    ShadowDepth = 2,
                    Opacity = _isDark ? 0.32 : 0.055
                }
            };
        }

        private void AddHeroKpi(string label, string value, bool peach)
        {
            var box = new Border
            {
                Margin = new Thickness(4),
                Padding = new Thickness(12, 9, 12, 9),
                CornerRadius = new CornerRadius(12),
                Background = new SolidColorBrush(Color.FromArgb(_isDark ? (byte)20 : (byte)26, 255, 255, 255)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(42, 255, 255, 255)),
                BorderThickness = new Thickness(1)
            };
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = label.ToUpperInvariant(), FontSize = 9.5, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromArgb(190, 226, 234, 250)) });
            sp.Children.Add(new TextBlock { Text = value, FontSize = 18, FontWeight = FontWeights.ExtraBold, Foreground = peach ? _pal.AccentPeachHero : Brushes.White, Margin = new Thickness(0, 1, 0, 0) });
            box.Child = sp;
            _heroKpiGrid.Children.Add(box);
        }

        private void RefreshData()
        {
            VaultData v = _store.Load();
            var sortedSems = GetSortedSemesters(v);
            if (_semFilter != "ALL" && !sortedSems.Any(s => s.id == _semFilter)) _semFilter = "ALL";
            if (_activeCourseId != null && !v.courses.Any(c => c.id == _activeCourseId)) _activeCourseId = null;

            // Hero KPIs
            _heroKpiGrid.Children.Clear();
            long totalBytes = v.files.Sum(f => f.size);
            AddHeroKpi("Semesters", v.semesters.Count.ToString(), false);
            AddHeroKpi("Courses", v.courses.Count.ToString(), false);
            AddHeroKpi("Total Files", v.files.Count.ToString(), false);
            AddHeroKpi("Archive Size", VaultConstants.FormatBytes(totalBytes), true);

            // Semester Tabs (showing COURSE counts, not file counts)
            _semTabsPanel.Children.Clear();
            Action<string, string, int> addTab = (id, label, count) =>
            {
                bool active = _semFilter == id;
                string capturedId = id;
                var tb = MakeRoundedButton(label + " (" + count + ")",
                    active ? _pal.AccentPrimary : Brushes.Transparent,
                    active ? _pal.AccentPrimaryText : _pal.TextSecondary,
                    active ? null : Brushes.Transparent,
                    () => { _semFilter = capturedId; _activeCourseId = null; RefreshData(); },
                    10, 32);
                tb.Margin = new Thickness(0, 0, 4, 2);
                tb.ToolTip = count + (count == 1 ? " course" : " courses");
                _semTabsPanel.Children.Add(tb);
            };
            addTab("ALL", "All Semesters", v.courses.Count);
            foreach (var s in sortedSems)
                addTab(s.id, VaultConstants.FormatSemester(s), v.courses.Count(c => c.semesterId == s.id));

            _contentHost.Children.Clear();
            string q = (_searchQuery ?? "").Trim().ToLowerInvariant();
            if (_activeCourseId != null || !string.IsNullOrEmpty(q))
            {
                RenderCourseDetailView(v, q);
            }
            else
            {
                RenderBentoOverview(v, sortedSems);
            }
        }

        private void RenderBentoOverview(VaultData v, List<SemesterItem> sortedSems)
        {
            var semObj = v.semesters.FirstOrDefault(s => s.id == _semFilter);
            var scopeCourses = _semFilter == "ALL" ? v.courses : v.courses.Where(c => c.semesterId == _semFilter).ToList();
            if (_catFilter != "ALL")
                scopeCourses = scopeCourses.Where(c => v.files.Any(f => f.courseId == c.id && f.category == _catFilter)).ToList();

            // Section header
            var hdr = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var hl = new StackPanel();
            bool isUnknownSem = semObj != null && (string.Equals(semObj.term, "Unknown", StringComparison.OrdinalIgnoreCase) || semObj.year <= 0);
            hl.Children.Add(new TextBlock
            {
                Text = semObj != null
                    ? (isUnknownSem ? (string.IsNullOrEmpty(semObj.label) ? "OTHER FACULTY RESOURCES" : semObj.label.ToUpperInvariant()) : VaultConstants.FormatSemester(semObj).ToUpperInvariant())
                    : "ALL SEMESTERS",
                FontSize = 10, FontWeight = FontWeights.Bold, Foreground = _pal.AccentPeachText
            });
            hl.Children.Add(new TextBlock
            {
                Text = semObj != null
                    ? (isUnknownSem ? "Unknown — Other Faculty Resources" : VaultConstants.FormatSemester(semObj) + " Courses")
                    : "All Courses",
                FontSize = 19, FontWeight = FontWeights.ExtraBold, Foreground = _pal.TextPrimary
            });
            hdr.Children.Add(hl);

            var hr = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (semObj != null)
            {
                SemesterItem capturedSem = semObj;
                var editSem = MakeRoundedButton("Edit Semester", _pal.BgCard, _pal.TextSecondary, _pal.BorderStrong, () => ShowSemesterDialog(capturedSem), 11, 31);
                editSem.Margin = new Thickness(0, 0, 7, 0);
                var copySemBtn = MakeRoundedButton("Copy Link", _pal.BgInput, _pal.AccentBlue, _pal.BorderStrong, () =>
                {
                    CopyToClipboard(VaultConstants.GetSemesterUrl(v, capturedSem), VaultConstants.FormatSemester(capturedSem) + " link copied!");
                }, 11, 31);
                copySemBtn.Margin = new Thickness(0, 0, 7, 0);
                hr.Children.Add(copySemBtn);
                hr.Children.Add(editSem);
                var delSem = MakeRoundedButton("Delete Semester", _pal.DangerBg, _pal.Danger, _pal.DangerBorder, () =>
                {
                    if (MessageBox.Show("Delete " + VaultConstants.FormatSemester(capturedSem) + " and all courses/files inside it?", "Confirm Delete", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
                    {
                        _store.DeleteSemester(capturedSem.id);
                        _semFilter = "ALL";
                    }
                }, 11, 31);
                delSem.Margin = new Thickness(0, 0, 7, 0);
                hr.Children.Add(delSem);
            }
            hr.Children.Add(MakeRoundedButton("+ Add Course", _pal.AccentPrimary, _pal.AccentPrimaryText, null, () => ShowCourseDialog(null, semObj != null ? semObj.id : null), 13, 31));
            Grid.SetColumn(hr, 1);
            hdr.Children.Add(hr);
            _contentHost.Children.Add(hdr);

            // Course Bento Cards Grid (3 columns)
            var cardsGrid = new UniformGrid { Columns = 3, Margin = new Thickness(-7, 0, -7, 18) };
            foreach (var c in scopeCourses.OrderBy(x => { var sx = v.semesters.FirstOrDefault(s => s.id == x.semesterId); return (sx == null || string.Equals(sx.term, "Unknown", StringComparison.OrdinalIgnoreCase) || sx.year <= 0) ? 1 : 0; }).ThenByDescending(x => { var sx = v.semesters.FirstOrDefault(s => s.id == x.semesterId); return sx != null ? sx.year * 10 + VaultConstants.TermOrder(sx.term) : 0; }).ThenBy(x => x.code))
            {
                CourseItem cc = c;
                var sem = v.semesters.FirstOrDefault(s => s.id == c.semesterId);
                var cFiles = v.files.Where(f => f.courseId == c.id).ToList();
                long bytes = cFiles.Sum(f => f.size);
                Brush accent = ToneAccent(c.code);
                Brush accentBg = ToneBg(c.code);

                var card = MakeCard(new Thickness(0));
                card.Margin = new Thickness(7);
                card.CornerRadius = new CornerRadius(15);
                card.ClipToBounds = true;
                card.Cursor = Cursors.Hand;
                card.MouseLeftButtonUp += (s, e) => { _activeCourseId = cc.id; RefreshData(); };
                card.MouseEnter += (s, e) => { card.BorderBrush = _pal.BorderStrong; };
                card.MouseLeave += (s, e) => { card.BorderBrush = _pal.Border; };

                var inner = new StackPanel();
                inner.Children.Add(new Border { Height = 4, Background = accent });
                var pad = new StackPanel { Margin = new Thickness(16, 13, 16, 14) };

                var topRow = new Grid { Margin = new Thickness(0, 0, 0, 10) };
                topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                topRow.Children.Add(MakeChip(c.code, accentBg, accent, null, true));
                var semTag = new TextBlock { Text = VaultConstants.FormatSemester(sem), FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = _pal.TextMuted, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(semTag, 2);
                topRow.Children.Add(semTag);
                pad.Children.Add(topRow);

                pad.Children.Add(new TextBlock { Text = c.title, FontSize = 15, FontWeight = FontWeights.ExtraBold, Foreground = _pal.TextPrimary, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 3) });
                string meta = (c.credits > 0 ? c.credits + " CR" : "") + (string.IsNullOrEmpty(c.section) ? "" : " · Sec " + c.section) + (string.IsNullOrEmpty(c.faculty) ? "" : " · " + c.faculty);
                pad.Children.Add(new TextBlock { Text = meta.Trim(' ', '·'), FontSize = 11.5, Foreground = _pal.TextMuted, Margin = new Thickness(0, 0, 0, 12) });

                var foot = new Border { BorderBrush = _pal.Border, BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 10, 0, 0) };
                var fg = new Grid();
                fg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                fg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                fg.Children.Add(new TextBlock { Text = cFiles.Count + " files · " + VaultConstants.FormatBytes(bytes), FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = _pal.TextSecondary, VerticalAlignment = VerticalAlignment.Center });

                var miniActs = new StackPanel { Orientation = Orientation.Horizontal };
                var lBtn = MakeRoundedButton("Link", _pal.BgInput, _pal.AccentBlue, _pal.Border, () => CopyToClipboard(VaultConstants.GetCourseUrl(v, cc), cc.code + " link copied!"), 7, 25);
                lBtn.Margin = new Thickness(0, 0, 4, 0);
                miniActs.Children.Add(lBtn);
                var uBtn = MakeRoundedButton("+ File", accentBg, accent, null, () => ShowUploadDialog(cc.semesterId, cc.id, null), 8, 25);
                uBtn.Margin = new Thickness(0, 0, 4, 0);
                miniActs.Children.Add(uBtn);
                var eBtn = MakeRoundedButton("Edit", _pal.BgInput, _pal.TextSecondary, _pal.Border, () => ShowCourseDialog(cc, cc.semesterId), 8, 25);
                eBtn.Margin = new Thickness(0, 0, 4, 0);
                miniActs.Children.Add(eBtn);
                miniActs.Children.Add(MakeRoundedButton("×", _pal.DangerBg, _pal.Danger, _pal.DangerBorder, () =>
                {
                    if (MessageBox.Show("Delete course " + cc.code + " and all its files?", "Confirm Delete", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
                        _store.DeleteCourse(cc.id);
                }, 8, 25));
                Grid.SetColumn(miniActs, 1);
                fg.Children.Add(miniActs);
                foot.Child = fg;
                pad.Children.Add(foot);
                inner.Children.Add(pad);
                card.Child = inner;
                cardsGrid.Children.Add(card);
            }

            // + Add Course Bento placeholder tile
            var addCard = new Border
            {
                Margin = new Thickness(7),
                CornerRadius = new CornerRadius(15),
                Background = _pal.BgCardSubtle,
                BorderBrush = _pal.BorderStrong,
                BorderThickness = new Thickness(1.4),
                MinHeight = 148,
                Cursor = Cursors.Hand
            };
            addCard.MouseLeftButtonUp += (s, e) => ShowCourseDialog(null, semObj != null ? semObj.id : null);
            var acStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            acStack.Children.Add(new TextBlock { Text = "+ Add Course", FontSize = 15, FontWeight = FontWeights.Bold, Foreground = _pal.AccentBlue, HorizontalAlignment = HorizontalAlignment.Center });
            acStack.Children.Add(new TextBlock { Text = "Create a new course card", FontSize = 11.5, Foreground = _pal.TextMuted, Margin = new Thickness(0, 3, 0, 0) });
            addCard.Child = acStack;
            cardsGrid.Children.Add(addCard);
            _contentHost.Children.Add(cardsGrid);

            // Lower Bento Row: Category Breakdown + GitHub Sync / Quick Actions
            var lower = new Grid();
            lower.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.25, GridUnitType.Star) });
            lower.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
            lower.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var catCard = MakeCard(new Thickness(18));
            var catStack = new StackPanel();
            catStack.Children.Add(new TextBlock { Text = "BREAKDOWN", FontSize = 10, FontWeight = FontWeights.Bold, Foreground = _pal.AccentPeachText });
            catStack.Children.Add(new TextBlock { Text = "Materials by type", FontSize = 16, FontWeight = FontWeights.ExtraBold, Foreground = _pal.TextPrimary, Margin = new Thickness(0, 1, 0, 10) });

            var catTiles = new UniformGrid { Columns = 2 };
            var scopeFiles = _semFilter == "ALL" ? v.files : v.files.Where(f => f.semesterId == _semFilter).ToList();
            foreach (var cat in VaultConstants.Categories)
            {
                string capturedCat = cat;
                var cf = scopeFiles.Where(f => f.category == cat).ToList();
                bool act = _catFilter == cat;
                var tile = new Border
                {
                    Margin = new Thickness(3), Padding = new Thickness(11, 9, 11, 9), CornerRadius = new CornerRadius(10),
                    Background = act ? _pal.BgBadgeBlue : _pal.BgCardSubtle,
                    BorderBrush = act ? _pal.AccentBlue : _pal.Border, BorderThickness = new Thickness(1), Cursor = Cursors.Hand
                };
                tile.MouseLeftButtonUp += (s, e) =>
                {
                    _catFilter = _catFilter == capturedCat ? "ALL" : capturedCat;
                    _suppressFilterEvents = true;
                    _catFilterCombo.SelectedItem = _catFilter;
                    _suppressFilterEvents = false;
                    RefreshData();
                };
                var tg = new Grid();
                tg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                tg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var tl = new StackPanel();
                tl.Children.Add(new TextBlock { Text = cat, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = _pal.TextPrimary });
                tl.Children.Add(new TextBlock { Text = VaultConstants.FormatBytes(cf.Sum(f => f.size)), FontSize = 10.5, Foreground = _pal.TextMuted });
                tg.Children.Add(tl);
                var tr = new TextBlock { Text = cf.Count.ToString(), FontSize = 15, FontWeight = FontWeights.ExtraBold, Foreground = _pal.AccentBlue, VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(tr, 1);
                tg.Children.Add(tr);
                tile.Child = tg;
                catTiles.Children.Add(tile);
            }
            catStack.Children.Add(catTiles);
            catCard.Child = catStack;
            Grid.SetColumn(catCard, 0);
            lower.Children.Add(catCard);

            // Sync & Quick Actions Bento Card
            var syncCard = MakeCard(new Thickness(18));
            var syStack = new StackPanel();
            syStack.Children.Add(new TextBlock { Text = "GITHUB SYNC & TOOLS", FontSize = 10, FontWeight = FontWeights.Bold, Foreground = _pal.AccentPeachText });
            syStack.Children.Add(new TextBlock { Text = "Auto-push & backups", FontSize = 16, FontWeight = FontWeights.ExtraBold, Foreground = _pal.TextPrimary, Margin = new Thickness(0, 1, 0, 10) });

            var autoBox = new Border { Background = _pal.BgCardSubtle, BorderBrush = _pal.Border, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 9, 12, 9), Margin = new Thickness(0, 0, 0, 10) };
            var asp = new StackPanel();
            var chk = new CheckBox { Content = "Auto-push to GitHub on every change", IsChecked = _gitSync.AutoPushEnabled, FontSize = 12.2, FontWeight = FontWeights.SemiBold, Foreground = _pal.TextPrimary };
            chk.Checked += (s, e) => _gitSync.SetAutoPush(true);
            chk.Unchecked += (s, e) => _gitSync.SetAutoPush(false);
            asp.Children.Add(chk);
            _gitStatusBox = new TextBlock { Text = _gitSync.StatusText, FontSize = 11, Foreground = _gitSync.IsError ? _pal.Danger : _pal.TextMuted, Margin = new Thickness(20, 4, 0, 0), TextWrapping = TextWrapping.Wrap };
            asp.Children.Add(_gitStatusBox);
            autoBox.Child = asp;
            syStack.Children.Add(autoBox);

            var b1 = MakeRoundedButton("Open Live GitHub Site ↗", _pal.AccentPrimary, _pal.AccentPrimaryText, null, () => Process.Start(new ProcessStartInfo(GitSyncManager.LiveSiteUrl) { UseShellExecute = true }), 12, 34);
            b1.Margin = new Thickness(0, 0, 0, 7); syStack.Children.Add(b1);
            var b2 = MakeRoundedButton("Open Local Preview ↗", _pal.BgInput, _pal.TextPrimary, _pal.BorderStrong, () => OpenWebsiteInBrowser(), 12, 33);
            b2.Margin = new Thickness(0, 0, 0, 7); syStack.Children.Add(b2);
            var b3 = MakeRoundedButton("Export Full Backup (.zip)", _pal.BgInput, _pal.TextPrimary, _pal.BorderStrong, () => ExportZipBackup(), 12, 33);
            b3.Margin = new Thickness(0, 0, 0, 7); syStack.Children.Add(b3);
            syStack.Children.Add(MakeRoundedButton("Open Uploads Folder", _pal.BgInput, _pal.TextSecondary, _pal.Border, () => OpenUploadsFolder(), 12, 33));

            syncCard.Child = syStack;
            Grid.SetColumn(syncCard, 2);
            lower.Children.Add(syncCard);
            _contentHost.Children.Add(lower);
        }

        private void RenderCourseDetailView(VaultData v, string q)
        {
            var crs = _activeCourseId != null ? v.courses.FirstOrDefault(c => c.id == _activeCourseId) : null;
            var sem = crs != null ? v.semesters.FirstOrDefault(s => s.id == crs.semesterId) : null;
            var baseFiles = crs != null ? v.files.Where(f => f.courseId == crs.id).ToList() : (_semFilter == "ALL" ? v.files : v.files.Where(f => f.semesterId == _semFilter).ToList());
            var visFiles = baseFiles.Where(f =>
            {
                if (_catFilter != "ALL" && f.category != _catFilter) return false;
                if (!string.IsNullOrEmpty(q))
                {
                    var fc = v.courses.FirstOrDefault(x => x.id == f.courseId);
                    string hay = ((f.title ?? "") + " " + (f.originalName ?? "") + " " + (f.notes ?? "") + " " + (f.category ?? "") + " " + (fc != null ? fc.code + " " + fc.title : "")).ToLowerInvariant();
                    if (!hay.Contains(q)) return false;
                }
                return true;
            }).ToList();

            var shell = MakeCard(new Thickness(22));
            var st = new StackPanel();

            var top = new Grid { Margin = new Thickness(0, 0, 0, 14) };
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var tl = new StackPanel();
            var back = MakeRoundedButton("← Back to Courses", _pal.BgInput, _pal.TextPrimary, _pal.Border, () =>
            {
                _activeCourseId = null;
                if (!string.IsNullOrEmpty(_searchQuery)) { _searchQuery = ""; _suppressFilterEvents = true; _searchBox.Text = ""; _suppressFilterEvents = false; }
                RefreshData();
            }, 12, 30);
            back.HorizontalAlignment = HorizontalAlignment.Left;
            back.Margin = new Thickness(0, 0, 0, 10);
            tl.Children.Add(back);
            tl.Children.Add(new TextBlock
            {
                Text = crs != null ? crs.code + " — " + crs.title : "Search results for \"" + _searchQuery.Trim() + "\"",
                FontSize = 21, FontWeight = FontWeights.ExtraBold, Foreground = _pal.TextPrimary
            });
            string meta = crs != null
                ? VaultConstants.FormatSemester(sem) + (crs.credits > 0 ? " · " + crs.credits + " CR" : "") + (string.IsNullOrEmpty(crs.section) ? "" : " · Sec " + crs.section) + (string.IsNullOrEmpty(crs.faculty) ? "" : " · " + crs.faculty) + " · " + visFiles.Count + " files · " + VaultConstants.FormatBytes(visFiles.Sum(f => f.size))
                : visFiles.Count + " matching files · " + VaultConstants.FormatBytes(visFiles.Sum(f => f.size));
            tl.Children.Add(new TextBlock { Text = meta, FontSize = 12.5, Foreground = _pal.TextSecondary, Margin = new Thickness(0, 3, 0, 0) });
            top.Children.Add(tl);

            if (crs != null)
            {
                CourseItem cc = crs;
                var tr = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Bottom };
                var lcBtn = MakeRoundedButton("Copy Link", _pal.BgInput, _pal.AccentBlue, _pal.BorderStrong, () => CopyToClipboard(VaultConstants.GetCourseUrl(v, cc), cc.code + " link copied!"), 12, 34);
                lcBtn.Margin = new Thickness(0, 0, 7, 0); tr.Children.Add(lcBtn);
                var uBtn = MakeRoundedButton("+ Upload Files", _pal.AccentPrimary, _pal.AccentPrimaryText, null, () => ShowUploadDialog(cc.semesterId, cc.id, null), 14, 34);
                uBtn.Margin = new Thickness(0, 0, 7, 0); tr.Children.Add(uBtn);
                var eBtn = MakeRoundedButton("Edit Course", _pal.BgInput, _pal.TextPrimary, _pal.BorderStrong, () => ShowCourseDialog(cc, cc.semesterId), 12, 34);
                eBtn.Margin = new Thickness(0, 0, 7, 0); tr.Children.Add(eBtn);
                tr.Children.Add(MakeRoundedButton("Delete", _pal.DangerBg, _pal.Danger, _pal.DangerBorder, () =>
                {
                    if (MessageBox.Show("Delete " + cc.code + " and all uploaded files?", "Confirm Delete", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
                    {
                        _store.DeleteCourse(cc.id);
                        _activeCourseId = null;
                    }
                }, 12, 34));
                Grid.SetColumn(tr, 1);
                top.Children.Add(tr);
            }
            st.Children.Add(top);

            st.Children.Add(new Border { Height = 1, Background = _pal.Border, Margin = new Thickness(0, 0, 0, 12) });

            // Category filter pills
            var pills = new WrapPanel { Margin = new Thickness(0, 0, 0, 14) };
            Action<string, string> addCatPill = (val, lbl) =>
            {
                bool act = _catFilter == val;
                string cv = val;
                var p = MakeRoundedButton(lbl, act ? _pal.AccentPrimary : _pal.BgCardSubtle, act ? _pal.AccentPrimaryText : _pal.TextSecondary, act ? null : _pal.Border, () =>
                {
                    _catFilter = cv;
                    _suppressFilterEvents = true;
                    _catFilterCombo.SelectedItem = cv;
                    _suppressFilterEvents = false;
                    RefreshData();
                }, 11, 28);
                p.CornerRadius = new CornerRadius(99);
                p.Margin = new Thickness(0, 0, 6, 6);
                pills.Children.Add(p);
            };
            addCatPill("ALL", "All (" + baseFiles.Count + ")");
            foreach (var cat in VaultConstants.Categories)
            {
                int cnt = baseFiles.Count(f => f.category == cat);
                if (cnt > 0) addCatPill(cat, cat + " (" + cnt + ")");
            }
            st.Children.Add(pills);

            if (visFiles.Count == 0)
            {
                st.Children.Add(new Border
                {
                    Background = _pal.BgCardSubtle, BorderBrush = _pal.BorderStrong, BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(12), Padding = new Thickness(28),
                    Child = new TextBlock { Text = "No files found — click + Upload Files or drag & drop files onto this window.", FontSize = 13, Foreground = _pal.TextMuted, HorizontalAlignment = HorizontalAlignment.Center }
                });
            }
            else
            {
                foreach (var f in visFiles)
                {
                    FileItem cf = f;
                    var row = new Border
                    {
                        Background = _pal.BgCardSubtle, BorderBrush = _pal.Border, BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(11), Padding = new Thickness(12, 9, 10, 9), Margin = new Thickness(0, 0, 0, 7)
                    };
                    var rg = new Grid();
                    rg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    rg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(116) });
                    rg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(76) });
                    rg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                    var fl = new StackPanel { Orientation = Orientation.Horizontal, Cursor = Cursors.Hand };
                    fl.MouseLeftButtonUp += (s, e) => OpenFileNative(cf);
                    string ext = (System.IO.Path.GetExtension(f.originalName ?? "") ?? "").TrimStart('.').ToUpperInvariant();
                    if (ext.Length > 4) ext = ext.Substring(0, 4);
                    fl.Children.Add(new Border
                    {
                        Width = 36, Height = 32, CornerRadius = new CornerRadius(8),
                        Background = ext == "PDF" ? _pal.DangerBg : _pal.BgBadgeBlue,
                        Margin = new Thickness(0, 0, 10, 0),
                        Child = new TextBlock { Text = string.IsNullOrEmpty(ext) ? "FILE" : ext, FontSize = 9.5, FontWeight = FontWeights.ExtraBold, Foreground = ext == "PDF" ? _pal.Danger : _pal.AccentBlue, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
                    });
                    var fm = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                    fm.Children.Add(new TextBlock { Text = (f.pinned ? "★ " : "") + (string.IsNullOrEmpty(f.title) ? f.originalName : f.title), FontSize = 13, FontWeight = FontWeights.Bold, Foreground = _pal.TextPrimary });
                    fm.Children.Add(new TextBlock { Text = f.originalName + (string.IsNullOrEmpty(f.notes) ? "" : " · " + f.notes), FontSize = 11, Foreground = _pal.TextMuted });
                    fl.Children.Add(fm);
                    rg.Children.Add(fl);

                    var catBadge = MakeChip(f.category, _pal.BgPill, _pal.TextSecondary, null, false);
                    catBadge.HorizontalAlignment = HorizontalAlignment.Center;
                    Grid.SetColumn(catBadge, 1); rg.Children.Add(catBadge);

                    var sz = new TextBlock { Text = VaultConstants.FormatBytes(f.size), FontSize = 11.5, Foreground = _pal.TextMuted, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 10, 0) };
                    Grid.SetColumn(sz, 2); rg.Children.Add(sz);

                    var acts = new StackPanel { Orientation = Orientation.Horizontal };
                    var lfBtn = MakeRoundedButton("Link", _pal.BgCard, _pal.AccentBlue, _pal.Border, () => CopyToClipboard(VaultConstants.GetFileUrl(v, cf), "Resource link copied!"), 8, 27);
                    lfBtn.Margin = new Thickness(0, 0, 4, 0); acts.Children.Add(lfBtn);
                    var pBtn = MakeRoundedButton(f.pinned ? "★" : "☆", f.pinned ? _pal.BgPillPeach : _pal.BgCard, f.pinned ? _pal.AccentPeachText : _pal.TextMuted, f.pinned ? _pal.BorderPeach : _pal.Border, () => _store.UpdateFile(cf.id, null, null, null, null, null, null, !cf.pinned), 8, 27);
                    pBtn.Margin = new Thickness(0, 0, 4, 0); acts.Children.Add(pBtn);
                    var oBtn = MakeRoundedButton("Open", _pal.BgCard, _pal.TextPrimary, _pal.Border, () => OpenFileNative(cf), 9, 27);
                    oBtn.Margin = new Thickness(0, 0, 4, 0); acts.Children.Add(oBtn);
                    var rvBtn = MakeRoundedButton("Folder", _pal.BgCard, _pal.TextSecondary, _pal.Border, () => RevealFileNative(cf), 8, 27);
                    rvBtn.Margin = new Thickness(0, 0, 4, 0); acts.Children.Add(rvBtn);
                    var edBtn = MakeRoundedButton("Edit", _pal.BgCard, _pal.TextSecondary, _pal.Border, () => ShowEditFileDialog(cf), 9, 27);
                    edBtn.Margin = new Thickness(0, 0, 4, 0); acts.Children.Add(edBtn);
                    acts.Children.Add(MakeRoundedButton("Del", _pal.DangerBg, _pal.Danger, _pal.DangerBorder, () =>
                    {
                        if (MessageBox.Show("Permanently delete \"" + cf.originalName + "\" from disk?", "Confirm Delete", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
                            _store.DeleteFile(cf.id);
                    }, 9, 27));
                    Grid.SetColumn(acts, 3); rg.Children.Add(acts);

                    row.Child = rg;
                    st.Children.Add(row);
                }
            }

            shell.Child = st;
            _contentHost.Children.Add(shell);
        }

        private Border MakeChip(string text, Brush bg, Brush fg, Brush border, bool bold)
        {
            return new Border
            {
                Background = bg,
                BorderBrush = border ?? Brushes.Transparent,
                BorderThickness = new Thickness(border != null ? 1 : 0),
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(9, 3, 9, 3),
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = text, FontSize = 11.2, FontWeight = bold ? FontWeights.Bold : FontWeights.SemiBold, Foreground = fg }
            };
        }

        // Native actions
        private void CopyToClipboard(string url, string msg)
        {
            try
            {
                Clipboard.SetText(url);
                if (_statusLabel != null)
                {
                    _statusLabel.Text = msg;
                    _statusLabel.ToolTip = url;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Copy failed: " + ex.Message, "EWU Vault");
            }
        }

        private void OpenFileNative(FileItem f)
        {
            string full = _store.GetFullFilePath(f);
            if (!File.Exists(full)) { MessageBox.Show("File missing on disk: " + full, "EWU Vault", MessageBoxButton.OK, MessageBoxImage.Error); return; }
            try { Process.Start(new ProcessStartInfo(full) { UseShellExecute = true }); }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Open Failed"); }
        }

        private void RevealFileNative(FileItem f)
        {
            string full = _store.GetFullFilePath(f);
            if (File.Exists(full)) Process.Start("explorer.exe", "/select,\"" + full + "\"");
        }

        private void OpenUploadsFolder()
        {
            _store.EnsureStorage();
            Process.Start("explorer.exe", "\"" + _store.UploadsDir + "\"");
        }

        private void OpenWebsiteInBrowser()
        {
            if (!string.IsNullOrEmpty(_server.BaseUrl))
            {
                Process.Start(new ProcessStartInfo(_server.BaseUrl) { UseShellExecute = true });
            }
            else
            {
                MessageBox.Show("Local web server did not start.", "EWU Vault", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void OpenWebAppWindow()
        {
            if (string.IsNullOrEmpty(_server.BaseUrl)) { OpenWebsiteInBrowser(); return; }
            string edge = @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe";
            if (!File.Exists(edge)) edge = @"C:\Program Files\Microsoft\Edge\Application\msedge.exe";
            if (File.Exists(edge))
            {
                Process.Start(edge, "--app=" + _server.BaseUrl + " --window-size=1280,840");
            }
            else
            {
                OpenWebsiteInBrowser();
            }
        }

        private void ExportZipBackup()
        {
            var dlg = new SaveFileDialog
            {
                Title = "Export Full EWU Vault Backup",
                Filter = "ZIP Archive (*.zip)|*.zip",
                FileName = "EWUVault_Backup_" + DateTime.Now.ToString("yyyy-MM-dd") + ".zip"
            };
            if (dlg.ShowDialog() == true)
            {
                try
                {
                    _store.ExportZipBackup(dlg.FileName);
                    MessageBox.Show("Full backup saved successfully to:\n" + dlg.FileName, "Backup Complete", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex) { MessageBox.Show("Backup failed: " + ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error); }
            }
        }

        // Modal Dialog Helpers
        private Window CreateDialog(string title, double width)
        {
            var w = new Window
            {
                Title = title, Owner = this, Width = width, SizeToContent = SizeToContent.Height,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                ResizeMode = ResizeMode.NoResize, Background = _pal.BgCard,
                FontFamily = new FontFamily("Segoe UI")
            };
            return w;
        }

        private TextBox DialogInput(string text)
        {
            return new TextBox
            {
                Text = text ?? "", Height = 34, Padding = new Thickness(9, 6, 9, 5),
                Background = _pal.BgInput, Foreground = _pal.TextPrimary,
                BorderBrush = _pal.BorderStrong, BorderThickness = new Thickness(1), FontSize = 13
            };
        }

        private TextBlock DialogLabel(string text)
        {
            return new TextBlock { Text = text, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = _pal.TextPrimary, Margin = new Thickness(0, 10, 0, 4) };
        }

        private void ShowSemesterDialog(SemesterItem existing)
        {
            bool isEdit = existing != null;
            var w = CreateDialog(isEdit ? "Edit Semester" : "Add Semester", 400);
            var sp = new StackPanel { Margin = new Thickness(20) };

            sp.Children.Add(DialogLabel("Term"));
            var termCb = new ComboBox { Height = 34, ItemsSource = VaultConstants.Terms, SelectedItem = isEdit ? existing.term : "Fall" };
            sp.Children.Add(termCb);

            sp.Children.Add(DialogLabel("Year (ignored for Unknown)"));
            var yearTb = DialogInput(isEdit ? (existing.year > 0 ? existing.year.ToString() : "") : DateTime.Now.Year.ToString());
            sp.Children.Add(yearTb);

            Action syncYearState = () =>
            {
                bool unk = termCb.SelectedItem != null && string.Equals(termCb.SelectedItem.ToString(), "Unknown", StringComparison.OrdinalIgnoreCase);
                yearTb.IsEnabled = !unk;
                if (unk) yearTb.Text = "";
                else if (string.IsNullOrWhiteSpace(yearTb.Text)) yearTb.Text = DateTime.Now.Year.ToString();
            };
            termCb.SelectionChanged += (s, e) => syncYearState();
            syncYearState();

            sp.Children.Add(DialogLabel("Label / Note (optional)"));
            var labelTb = DialogInput(isEdit ? existing.label : "");
            sp.Children.Add(labelTb);

            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
            var cancel = MakeRoundedButton("Cancel", _pal.BgInput, _pal.TextPrimary, _pal.Border, () => w.Close(), 14, 34);
            cancel.Margin = new Thickness(0, 0, 8, 0);
            btns.Children.Add(cancel);
            btns.Children.Add(MakeRoundedButton(isEdit ? "Save Changes" : "Create Semester", _pal.AccentPrimary, _pal.AccentPrimaryText, null, () =>
            {
                string chosenTerm = termCb.SelectedItem != null ? termCb.SelectedItem.ToString() : "Fall";
                bool isUnk = string.Equals(chosenTerm, "Unknown", StringComparison.OrdinalIgnoreCase);
                int yr = 0;
                if (!isUnk && (!int.TryParse(yearTb.Text.Trim(), out yr) || yr < 2000 || yr > 2100))
                {
                    MessageBox.Show("Enter a valid year (2000 - 2100), or choose Unknown.", "Validation");
                    return;
                }
                if (isEdit) _store.UpdateSemester(existing.id, chosenTerm, yr, labelTb.Text);
                else _store.AddSemester(chosenTerm, yr, labelTb.Text);
                w.Close();
            }, 16, 34));
            sp.Children.Add(btns);
            w.Content = sp;
            w.ShowDialog();
        }

        private void ShowCourseDialog(CourseItem existing, string defaultSemId)
        {
            var v = _store.Load();
            var sems = GetSortedSemesters(v);
            if (sems.Count == 0) { ShowSemesterDialog(null); return; }

            bool isEdit = existing != null;
            var w = CreateDialog(isEdit ? "Edit Course" : "Add Course", 440);
            var sp = new StackPanel { Margin = new Thickness(20) };

            sp.Children.Add(DialogLabel("Semester"));
            var semCb = new ComboBox
            {
                Height = 34,
                ItemsSource = sems.Select(s => new KeyValuePair<string, string>(s.id, VaultConstants.FormatSemester(s))).ToList(),
                DisplayMemberPath = "Value", SelectedValuePath = "Key",
                SelectedValue = isEdit ? existing.semesterId : (defaultSemId ?? sems[0].id)
            };
            sp.Children.Add(semCb);

            sp.Children.Add(DialogLabel("Course Code (e.g., CSE103)"));
            var codeTb = DialogInput(isEdit ? existing.code : "");
            sp.Children.Add(codeTb);

            sp.Children.Add(DialogLabel("Course Title"));
            var titleTb = DialogInput(isEdit ? existing.title : "");
            sp.Children.Add(titleTb);

            sp.Children.Add(DialogLabel("Credits"));
            var crTb = DialogInput(isEdit ? existing.credits.ToString() : "3");
            sp.Children.Add(crTb);

            sp.Children.Add(DialogLabel("Section (optional)"));
            var secTb = DialogInput(isEdit ? existing.section : "");
            sp.Children.Add(secTb);

            sp.Children.Add(DialogLabel("Faculty (optional)"));
            var facTb = DialogInput(isEdit ? existing.faculty : "");
            sp.Children.Add(facTb);

            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
            var cancel = MakeRoundedButton("Cancel", _pal.BgInput, _pal.TextPrimary, _pal.Border, () => w.Close(), 14, 34);
            cancel.Margin = new Thickness(0, 0, 8, 0);
            btns.Children.Add(cancel);
            btns.Children.Add(MakeRoundedButton(isEdit ? "Save Changes" : "Add Course", _pal.AccentPrimary, _pal.AccentPrimaryText, null, () =>
            {
                if (string.IsNullOrWhiteSpace(codeTb.Text) || string.IsNullOrWhiteSpace(titleTb.Text))
                {
                    MessageBox.Show("Course code and title are required.", "Validation");
                    return;
                }
                double cr = 0; double.TryParse(crTb.Text.Trim(), out cr);
                if (isEdit) _store.UpdateCourse(existing.id, semCb.SelectedValue.ToString(), codeTb.Text, titleTb.Text, cr, secTb.Text, facTb.Text);
                else
                {
                    var added = _store.AddCourse(semCb.SelectedValue.ToString(), codeTb.Text, titleTb.Text, cr, secTb.Text, facTb.Text);
                    if (added != null) _expandedCourses.Add(added.id);
                }
                w.Close();
            }, 16, 34));
            sp.Children.Add(btns);
            w.Content = sp;
            w.ShowDialog();
        }

        private void ShowUploadDialog(string defaultSemId, string defaultCourseId, string[] preselectedPaths)
        {
            var v = _store.Load();
            var sems = GetSortedSemesters(v);
            if (sems.Count == 0) { MessageBox.Show("Add a semester first before uploading files."); ShowSemesterDialog(null); return; }

            List<string> files = preselectedPaths != null ? new List<string>(preselectedPaths) : new List<string>();
            var w = CreateDialog("Upload Materials to EWU Vault", 460);
            var sp = new StackPanel { Margin = new Thickness(20) };

            sp.Children.Add(DialogLabel("Semester"));
            var semCb = new ComboBox
            {
                Height = 34,
                ItemsSource = sems.Select(s => new KeyValuePair<string, string>(s.id, VaultConstants.FormatSemester(s))).ToList(),
                DisplayMemberPath = "Value", SelectedValuePath = "Key",
                SelectedValue = defaultSemId ?? (_semFilter != "ALL" ? _semFilter : sems[0].id)
            };
            sp.Children.Add(semCb);

            sp.Children.Add(DialogLabel("Course"));
            var crsCb = new ComboBox { Height = 34, DisplayMemberPath = "Value", SelectedValuePath = "Key" };
            Action<string> fillCourses = (pref) =>
            {
                string sid = semCb.SelectedValue != null ? semCb.SelectedValue.ToString() : "";
                var list = v.courses.Where(c => c.semesterId == sid).Select(c => new KeyValuePair<string, string>(c.id, c.code + " — " + c.title)).ToList();
                crsCb.ItemsSource = list;
                if (list.Count > 0) crsCb.SelectedValue = (!string.IsNullOrEmpty(pref) && list.Any(x => x.Key == pref)) ? pref : list[0].Key;
            };
            fillCourses(defaultCourseId);
            semCb.SelectionChanged += (s, e) => fillCourses(null);
            sp.Children.Add(crsCb);

            sp.Children.Add(DialogLabel("Category"));
            var catCb = new ComboBox { Height = 34, ItemsSource = VaultConstants.Categories, SelectedIndex = 0 };
            sp.Children.Add(catCb);

            sp.Children.Add(DialogLabel("Display Title (optional for multiple files)"));
            var titleTb = DialogInput(files.Count == 1 ? System.IO.Path.GetFileNameWithoutExtension(files[0]) : "");
            sp.Children.Add(titleTb);

            sp.Children.Add(DialogLabel("Notes (optional)"));
            var notesTb = DialogInput("");
            sp.Children.Add(notesTb);

            var fileInfoLbl = new TextBlock { FontSize = 12, Foreground = _pal.TextSecondary, Margin = new Thickness(0, 12, 0, 6), TextWrapping = TextWrapping.Wrap };
            Action updateFileLabel = () =>
            {
                fileInfoLbl.Text = files.Count == 0
                    ? "No files chosen yet."
                    : files.Count + " file(s) ready: " + string.Join(", ", files.Select(System.IO.Path.GetFileName).Take(3)) + (files.Count > 3 ? "..." : "");
            };
            updateFileLabel();
            sp.Children.Add(fileInfoLbl);

            sp.Children.Add(MakeRoundedButton("Choose Files from PC...", _pal.BgInput, _pal.TextPrimary, _pal.BorderStrong, () =>
            {
                var dlg = new OpenFileDialog { Multiselect = true, Title = "Select University Materials" };
                if (dlg.ShowDialog() == true)
                {
                    files.AddRange(dlg.FileNames);
                    if (files.Count == 1 && string.IsNullOrWhiteSpace(titleTb.Text))
                        titleTb.Text = System.IO.Path.GetFileNameWithoutExtension(files[0]);
                    updateFileLabel();
                }
            }, 14, 34));

            var pinChk = new CheckBox { Content = "Pin as important material", Margin = new Thickness(0, 12, 0, 0), Foreground = _pal.TextPrimary };
            sp.Children.Add(pinChk);

            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
            var cancel = MakeRoundedButton("Cancel", _pal.BgInput, _pal.TextPrimary, _pal.Border, () => w.Close(), 14, 34);
            cancel.Margin = new Thickness(0, 0, 8, 0);
            btns.Children.Add(cancel);
            btns.Children.Add(MakeRoundedButton("Upload Now", _pal.AccentPrimary, _pal.AccentPrimaryText, null, () =>
            {
                if (crsCb.SelectedValue == null) { MessageBox.Show("Please add a course to this semester first.", "Validation"); return; }
                if (files.Count == 0) { MessageBox.Show("Choose at least one file to upload.", "Validation"); return; }
                string sid = semCb.SelectedValue.ToString();
                string cid = crsCb.SelectedValue.ToString();
                string cat = catCb.SelectedItem.ToString();
                bool pin = pinChk.IsChecked == true;
                try
                {
                    bool hasLarge = false;
                    foreach (var p in files)
                    {
                        if (new FileInfo(p).Length > 95L * 1024L * 1024L) hasLarge = true;
                        string t = files.Count == 1 ? titleTb.Text : "";
                        _store.AddFileFromPath(p, sid, cid, cat, t, notesTb.Text, pin);
                    }
                    _expandedCourses.Add(cid);
                    w.Close();
                    if (hasLarge)
                    {
                        MessageBox.Show("One or more files exceed 95 MB. GitHub rejects single files over 100 MB, so auto-push may fail for those files.", "GitHub Size Notice", MessageBoxButton.OK, MessageBoxImage.Warning);
                    }
                }
                catch (Exception ex) { MessageBox.Show("Upload failed: " + ex.Message, "Error"); }
            }, 16, 34));
            sp.Children.Add(btns);
            w.Content = sp;
            w.ShowDialog();
        }

        private void ShowEditFileDialog(FileItem file)
        {
            var v = _store.Load();
            var sems = GetSortedSemesters(v);
            var w = CreateDialog("Edit Material Details", 460);
            var sp = new StackPanel { Margin = new Thickness(20) };

            sp.Children.Add(DialogLabel("Display Title"));
            var titleTb = DialogInput(file.title);
            sp.Children.Add(titleTb);

            sp.Children.Add(DialogLabel("Filename (with extension)"));
            var nameTb = DialogInput(file.originalName);
            sp.Children.Add(nameTb);

            sp.Children.Add(DialogLabel("Semester"));
            var semCb = new ComboBox
            {
                Height = 34,
                ItemsSource = sems.Select(s => new KeyValuePair<string, string>(s.id, VaultConstants.FormatSemester(s))).ToList(),
                DisplayMemberPath = "Value", SelectedValuePath = "Key",
                SelectedValue = file.semesterId
            };
            sp.Children.Add(semCb);

            sp.Children.Add(DialogLabel("Course"));
            var crsCb = new ComboBox { Height = 34, DisplayMemberPath = "Value", SelectedValuePath = "Key" };
            Action<string> fillCourses = (pref) =>
            {
                string sid = semCb.SelectedValue != null ? semCb.SelectedValue.ToString() : "";
                var list = v.courses.Where(c => c.semesterId == sid).Select(c => new KeyValuePair<string, string>(c.id, c.code + " — " + c.title)).ToList();
                crsCb.ItemsSource = list;
                if (list.Count > 0) crsCb.SelectedValue = (!string.IsNullOrEmpty(pref) && list.Any(x => x.Key == pref)) ? pref : list[0].Key;
            };
            fillCourses(file.courseId);
            semCb.SelectionChanged += (s, e) => fillCourses(null);
            sp.Children.Add(crsCb);

            sp.Children.Add(DialogLabel("Category"));
            var catCb = new ComboBox { Height = 34, ItemsSource = VaultConstants.Categories, SelectedItem = file.category };
            sp.Children.Add(catCb);

            sp.Children.Add(DialogLabel("Notes / Description"));
            var notesTb = DialogInput(file.notes);
            sp.Children.Add(notesTb);

            var pinChk = new CheckBox { Content = "Pin as important material", IsChecked = file.pinned, Margin = new Thickness(0, 12, 0, 0), Foreground = _pal.TextPrimary };
            sp.Children.Add(pinChk);

            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
            var cancel = MakeRoundedButton("Cancel", _pal.BgInput, _pal.TextPrimary, _pal.Border, () => w.Close(), 14, 34);
            cancel.Margin = new Thickness(0, 0, 8, 0);
            btns.Children.Add(cancel);
            btns.Children.Add(MakeRoundedButton("Save Changes", _pal.AccentPrimary, _pal.AccentPrimaryText, null, () =>
            {
                _store.UpdateFile(
                    file.id,
                    titleTb.Text,
                    nameTb.Text,
                    semCb.SelectedValue != null ? semCb.SelectedValue.ToString() : null,
                    crsCb.SelectedValue != null ? crsCb.SelectedValue.ToString() : null,
                    catCb.SelectedItem != null ? catCb.SelectedItem.ToString() : null,
                    notesTb.Text,
                    pinChk.IsChecked == true
                );
                w.Close();
            }, 16, 34));
            sp.Children.Add(btns);
            w.Content = sp;
            w.ShowDialog();
        }
    }

    public static class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            string exeDir = AppDomain.CurrentDomain.BaseDirectory;
            // Support running either from root or from desktop/
            if (!Directory.Exists(System.IO.Path.Combine(exeDir, "web")))
            {
                string parent = Directory.GetParent(exeDir.TrimEnd('\\')).FullName;
                if (Directory.Exists(System.IO.Path.Combine(parent, "web"))) exeDir = parent;
            }

            var store = new VaultStore(exeDir);
            var server = new VaultHttpServer(store);
            server.Start();
            var gitSync = new GitSyncManager(store);

            if (args != null && args.Any(a => a == "--server-only"))
            {
                Thread.Sleep(Timeout.Infinite);
                return;
            }

            var app = new Application();
            app.Exit += (s, e) => server.Stop();
            var win = new MainWindow(store, server, gitSync);
            app.Run(win);
        }
    }
}
