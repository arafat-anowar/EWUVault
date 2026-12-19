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

        public static readonly string[] Terms = new string[] { "Spring", "Summer", "Fall" };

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
                item = new SemesterItem
                {
                    id = VaultConstants.GenId("sem"),
                    term = string.IsNullOrWhiteSpace(term) ? "Fall" : term.Trim(),
                    year = year > 1999 && year < 2200 ? year : DateTime.Now.Year,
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
                if (year.HasValue && year.Value > 1999 && year.Value < 2200) item.year = year.Value;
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
        private HashSet<string> _expandedCourses = new HashSet<string>();

        private Grid _rootGrid;
        private StackPanel _semestersPanel;
        private StackPanel _sidebarCatPanel;
        private TextBlock _sidebarTotalSize;
        private TextBlock _sidebarSummaryText;
        private Border _storageBarFill;
        private ComboBox _sidebarSemCombo;
        private ComboBox _catFilterCombo;
        private TextBox _searchBox;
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

            Title = "EWU Vault — Desktop Course Materials Manager";
            Width = 1180;
            Height = 780;
            MinWidth = 880;
            MinHeight = 560;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            FontFamily = new FontFamily("Segoe UI");
            AllowDrop = true;

            try
            {
                string icoPath = System.IO.Path.Combine(_store.RootDir, "EWUVault.ico");
                if (File.Exists(icoPath))
                {
                    Icon = BitmapFrame.Create(new Uri(icoPath, UriKind.Absolute));
                }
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
                        if (filesOnly.Length > 0) ShowUploadDialog(null, null, filesOnly);
                    }
                }
            };

            _store.VaultChanged += () =>
            {
                Dispatcher.BeginInvoke(new Action(() => RefreshData()));
            };

            _gitSync.StatusChanged += () =>
            {
                Dispatcher.BeginInvoke(new Action(() => UpdateGitStatusUI()));
            };

            // Expand first course initially
            var initVault = _store.Load();
            var sortedSems = GetSortedSemesters(initVault);
            if (sortedSems.Count > 0)
            {
                var firstCrs = initVault.courses.FirstOrDefault(c => c.semesterId == sortedSems[0].id);
                if (firstCrs != null) _expandedCourses.Add(firstCrs.id);
            }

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
            {
                _statusDot.Fill = _gitSync.IsError ? _pal.Danger : _pal.AccentBlue;
            }
            if (_gitStatusBox != null)
            {
                _gitStatusBox.Text = _gitSync.StatusText + (_gitSync.IsError && !string.IsNullOrEmpty(_gitSync.LastError) ? "\n" + _gitSync.LastError : "");
                _gitStatusBox.Foreground = _gitSync.IsError ? _pal.Danger : _pal.TextMuted;
            }
        }

        private List<SemesterItem> GetSortedSemesters(VaultData v)
        {
            return v.semesters
                .OrderByDescending(s => s.year)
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
            var tb = new TextBlock
            {
                Text = text,
                Foreground = fg,
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            b.Child = tb;
            b.MouseLeftButtonUp += (s, e) => { e.Handled = true; if (onClick != null) onClick(); };
            b.MouseEnter += (s, e) => { b.Opacity = 0.88; };
            b.MouseLeave += (s, e) => { b.Opacity = 1.0; };
            return b;
        }

        private void RebuildShell()
        {
            _pal = _isDark ? ThemePalette.Dark() : ThemePalette.Light();
            Background = _pal.BgPage;

            _rootGrid = new Grid();
            _rootGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // topbar
            _rootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // scroll body

            // 1. TOP NAVBAR
            var nav = new Border
            {
                Background = _pal.BgNav,
                BorderBrush = _pal.Border,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(24, 11, 24, 11)
            };
            var navInner = new Grid { MaxWidth = 1160 };
            navInner.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            navInner.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            // Brand
            var brand = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var logo = new Border
            {
                Width = 38, Height = 38, CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#233154")),
                Margin = new Thickness(0, 0, 11, 0),
                Child = new TextBlock
                {
                    Text = "EV", Foreground = _pal.AccentPeachHero, FontWeight = FontWeights.ExtraBold,
                    FontSize = 14, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
                }
            };
            brand.Children.Add(logo);
            var brandText = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            brandText.Children.Add(new TextBlock { Text = "EWU Vault Desktop", FontWeight = FontWeights.Bold, FontSize = 15, Foreground = _pal.TextPrimary });
            brandText.Children.Add(new TextBlock { Text = "East West University · PC File Manager", FontSize = 11.5, Foreground = _pal.TextMuted });
            brand.Children.Add(brandText);
            Grid.SetColumn(brand, 0);
            navInner.Children.Add(brand);

            // Right actions
            var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var statusWrap = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            _statusDot = new Ellipse { Width = 7, Height = 7, Fill = _gitSync.IsError ? _pal.Danger : _pal.AccentBlue, Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center };
            statusWrap.Children.Add(_statusDot);
            _statusLabel = new TextBlock { Text = _gitSync.StatusText, FontSize = 12, Foreground = _pal.TextMuted, VerticalAlignment = VerticalAlignment.Center };
            statusWrap.Children.Add(_statusLabel);
            actions.Children.Add(statusWrap);

            // Theme toggle circle
            var themeBtn = new Border
            {
                Width = 34, Height = 34, CornerRadius = new CornerRadius(17),
                Background = _pal.BgCard, BorderBrush = _pal.Border, BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 10, 0), Cursor = Cursors.Hand,
                ToolTip = "Toggle light / dark theme",
                Child = new TextBlock
                {
                    Text = _isDark ? "☀" : "◐", FontSize = 15, Foreground = _pal.TextPrimary,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
                }
            };
            themeBtn.MouseLeftButtonUp += (s, e) => ToggleTheme();
            actions.Children.Add(themeBtn);

            var webBtn = MakeRoundedButton("Open Website ↗", _pal.BgInput, _pal.TextPrimary, _pal.BorderStrong, () => OpenWebsiteInBrowser(), 13, 34);
            webBtn.Margin = new Thickness(0, 0, 8, 0);
            actions.Children.Add(webBtn);

            var upBtn = MakeRoundedButton("+ Upload File", _pal.AccentPrimary, _pal.AccentPrimaryText, null, () => ShowUploadDialog(null, null, null), 15, 34);
            actions.Children.Add(upBtn);

            Grid.SetColumn(actions, 1);
            navInner.Children.Add(actions);
            nav.Child = navInner;
            Grid.SetRow(nav, 0);
            _rootGrid.Children.Add(nav);

            // 2. SCROLL BODY
            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Background = _pal.BgPage };
            var bodyStack = new StackPanel();

            // HERO BANNER
            var hero = new Grid { Height = 152, ClipToBounds = true };
            string bannerPath = System.IO.Path.Combine(_store.WebDir, "assets", "campus-banner.jpg");
            if (File.Exists(bannerPath))
            {
                try
                {
                    var img = new Image
                    {
                        Source = new BitmapImage(new Uri(bannerPath, UriKind.Absolute)),
                        Stretch = Stretch.UniformToFill,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    hero.Children.Add(img);
                }
                catch { }
            }
            var overlay = new Border
            {
                Background = new LinearGradientBrush(
                    Color.FromArgb(232, 22, 31, 56),
                    Color.FromArgb(192, 34, 44, 74),
                    0)
            };
            hero.Children.Add(overlay);

            var heroContent = new StackPanel { MaxWidth = 1160, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(24, 0, 24, 0) };
            var eyebrow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 7) };
            eyebrow.Children.Add(new Ellipse { Width = 7, Height = 7, Fill = _pal.AccentPeachHero, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center });
            eyebrow.Children.Add(new TextBlock { Text = "YOUR ACADEMIC VAULT · DESKTOP APP", FontSize = 10.5, FontWeight = FontWeights.Bold, Foreground = _pal.AccentPeachHero });
            heroContent.Children.Add(eyebrow);

            var heroTitle = new TextBlock { FontSize = 31, FontWeight = FontWeights.ExtraBold, Foreground = Brushes.White, Margin = new Thickness(0, 0, 0, 6) };
            heroTitle.Inlines.Add("Course materials, ");
            heroTitle.Inlines.Add(new System.Windows.Documents.Run("at a glance.") { Foreground = _pal.AccentPeachHero });
            heroContent.Children.Add(heroTitle);

            heroContent.Children.Add(new TextBlock
            {
                Text = "Drag & drop files from your PC to upload, rename, edit, or delete semester-wise — synced live with your website.",
                FontSize = 13.5, Foreground = new SolidColorBrush(Color.FromArgb(222, 236, 242, 255))
            });
            hero.Children.Add(heroContent);
            bodyStack.Children.Add(hero);

            // MAIN TWO-COLUMN DASHBOARD
            var dash = new Grid { MaxWidth = 1160, Margin = new Thickness(24, 22, 24, 34) };
            dash.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            dash.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22, GridUnitType.Pixel) });
            dash.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(320, GridUnitType.Pixel) });

            // LEFT COLUMN
            var leftCol = new StackPanel();

            // Card 1: Search & Dropzone
            var searchCard = MakeCard(new Thickness(20));
            searchCard.Margin = new Thickness(0, 0, 0, 18);
            var scStack = new StackPanel();
            scStack.Children.Add(MakeSectionHeader("Find & upload materials", "⌕", false));

            var filterGrid = new Grid { Margin = new Thickness(0, 12, 0, 0) };
            filterGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.4, GridUnitType.Star) });
            filterGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            filterGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var sfLeft = new StackPanel();
            sfLeft.Children.Add(new TextBlock { Text = "Search across vault", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = _pal.TextPrimary, Margin = new Thickness(0, 0, 0, 5) });
            _searchBox = new TextBox
            {
                Text = _searchQuery, Height = 36, Padding = new Thickness(10, 7, 10, 6),
                Background = _pal.BgInput, Foreground = _pal.TextPrimary,
                BorderBrush = _pal.Border, BorderThickness = new Thickness(1), FontSize = 13
            };
            _searchBox.TextChanged += (s, e) => { if (!_suppressFilterEvents) { _searchQuery = _searchBox.Text; RefreshData(); } };
            sfLeft.Children.Add(_searchBox);
            Grid.SetColumn(sfLeft, 0);
            filterGrid.Children.Add(sfLeft);

            var sfRight = new StackPanel();
            sfRight.Children.Add(new TextBlock { Text = "Category filter", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = _pal.TextPrimary, Margin = new Thickness(0, 0, 0, 5) });
            _catFilterCombo = new ComboBox { Height = 36, FontSize = 13 };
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
            sfRight.Children.Add(_catFilterCombo);
            Grid.SetColumn(sfRight, 2);
            filterGrid.Children.Add(sfRight);
            scStack.Children.Add(filterGrid);

            // Drag & Drop bar
            var dropBar = new Border
            {
                Margin = new Thickness(0, 14, 0, 0),
                Padding = new Thickness(14, 11, 14, 11),
                CornerRadius = new CornerRadius(11),
                Background = _pal.BgCardSubtle,
                BorderBrush = _pal.BorderStrong,
                BorderThickness = new Thickness(1.2),
                Cursor = Cursors.Hand
            };
            var dbGrid = new Grid();
            dbGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            dbGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var dbCopy = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            dbCopy.Children.Add(new TextBlock { Text = "Drop files anywhere on this window to upload", FontWeight = FontWeights.Bold, FontSize = 13, Foreground = _pal.TextPrimary });
            dbCopy.Children.Add(new TextBlock { Text = "Or click here to pick PDF, PPTX, DOCX, images, ZIP, code files from PC", FontSize = 11.5, Foreground = _pal.TextMuted });
            dbGrid.Children.Add(dbCopy);
            var browsePill = new Border
            {
                Padding = new Thickness(11, 5, 11, 5), CornerRadius = new CornerRadius(99),
                Background = _pal.BgCard, BorderBrush = _pal.Border, BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = "Browse PC", FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = _pal.TextPrimary }
            };
            Grid.SetColumn(browsePill, 1);
            dbGrid.Children.Add(browsePill);
            dropBar.Child = dbGrid;
            dropBar.MouseLeftButtonUp += (s, e) => ShowUploadDialog(null, null, null);
            scStack.Children.Add(dropBar);

            searchCard.Child = scStack;
            leftCol.Children.Add(searchCard);

            // Card 2: Semesters & Courses
            var semCard = MakeCard(new Thickness(20));
            var semCardStack = new StackPanel();
            var semTop = new Grid { Margin = new Thickness(0, 0, 0, 14) };
            semTop.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            semTop.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var stLeft = new StackPanel();
            stLeft.Children.Add(new TextBlock { Text = "SEMESTER ARCHIVE", FontSize = 10.5, FontWeight = FontWeights.Bold, Foreground = _pal.AccentPeachText, Margin = new Thickness(0, 0, 0, 3) });
            stLeft.Children.Add(new TextBlock { Text = "Manage semesters and courses", FontSize = 19, FontWeight = FontWeights.ExtraBold, Foreground = _pal.TextPrimary });
            semTop.Children.Add(stLeft);

            var addSemBtn = MakeRoundedButton("+ Semester", _pal.BgCard, _pal.TextPrimary, _pal.BorderStrong, () => ShowSemesterDialog(null), 15, 34);
            Grid.SetColumn(addSemBtn, 1);
            semTop.Children.Add(addSemBtn);
            semCardStack.Children.Add(semTop);

            _semestersPanel = new StackPanel();
            semCardStack.Children.Add(_semestersPanel);

            semCard.Child = semCardStack;
            leftCol.Children.Add(semCard);

            Grid.SetColumn(leftCol, 0);
            dash.Children.Add(leftCol);

            // RIGHT SIDEBAR
            var sideCard = MakeCard(new Thickness(18));
            sideCard.VerticalAlignment = VerticalAlignment.Top;
            var sideStack = new StackPanel();
            sideStack.Children.Add(MakeSectionHeader("EWU Vault Overview", "▦", false));

            sideStack.Children.Add(new TextBlock { Text = "ACTIVE SEMESTER", FontSize = 10, FontWeight = FontWeights.Bold, Foreground = _pal.TextMuted, Margin = new Thickness(0, 14, 0, 5) });
            _sidebarSemCombo = new ComboBox { Height = 36, FontSize = 12.5, Margin = new Thickness(0, 0, 0, 14) };
            _sidebarSemCombo.SelectionChanged += (s, e) =>
            {
                if (!_suppressFilterEvents && _sidebarSemCombo.SelectedValue != null)
                {
                    _semFilter = _sidebarSemCombo.SelectedValue.ToString();
                    RefreshData();
                }
            };
            sideStack.Children.Add(_sidebarSemCombo);

            var catTableBorder = new Border
            {
                BorderBrush = _pal.Border, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(11),
                Background = _pal.BgCardSubtle, Padding = new Thickness(0)
            };
            _sidebarCatPanel = new StackPanel();
            catTableBorder.Child = _sidebarCatPanel;
            sideStack.Children.Add(catTableBorder);

            // Storage bar
            var storHead = new Grid { Margin = new Thickness(0, 15, 0, 6) };
            storHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            storHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            storHead.Children.Add(new TextBlock { Text = "Vault storage", FontSize = 12, Foreground = _pal.TextSecondary });
            _sidebarTotalSize = new TextBlock { Text = "0 KB", FontSize = 12, FontWeight = FontWeights.Bold, Foreground = _pal.TextPrimary };
            Grid.SetColumn(_sidebarTotalSize, 1);
            storHead.Children.Add(_sidebarTotalSize);
            sideStack.Children.Add(storHead);

            var track = new Border { Height = 7, CornerRadius = new CornerRadius(4), Background = _pal.BgPill, ClipToBounds = true };
            _storageBarFill = new Border { Height = 7, CornerRadius = new CornerRadius(4), Background = _pal.AccentBlue, HorizontalAlignment = HorizontalAlignment.Left, Width = 18 };
            track.Child = _storageBarFill;
            sideStack.Children.Add(track);

            _sidebarSummaryText = new TextBlock { Text = "", FontSize = 11.5, Foreground = _pal.TextMuted, Margin = new Thickness(0, 8, 0, 14), TextWrapping = TextWrapping.Wrap };
            sideStack.Children.Add(_sidebarSummaryText);

            // GitHub Auto-Push controls
            var syncCard = new Border
            {
                Background = _pal.BgCardSubtle,
                BorderBrush = _pal.Border,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(11, 9, 11, 9),
                Margin = new Thickness(0, 0, 0, 10)
            };
            var syncSp = new StackPanel();
            var autoChk = new CheckBox
            {
                Content = "Auto-push to GitHub on change",
                IsChecked = _gitSync.AutoPushEnabled,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = _pal.TextPrimary
            };
            autoChk.Checked += (s, e) => _gitSync.SetAutoPush(true);
            autoChk.Unchecked += (s, e) => _gitSync.SetAutoPush(false);
            syncSp.Children.Add(autoChk);
            _gitStatusBox = new TextBlock
            {
                Text = _gitSync.StatusText,
                FontSize = 11,
                Foreground = _gitSync.IsError ? _pal.Danger : _pal.TextMuted,
                Margin = new Thickness(20, 4, 0, 0),
                TextWrapping = TextWrapping.Wrap
            };
            syncSp.Children.Add(_gitStatusBox);
            syncCard.Child = syncSp;
            sideStack.Children.Add(syncCard);

            var liveGhBtn = MakeRoundedButton("Open Live GitHub Site ↗", _pal.AccentPrimary, _pal.AccentPrimaryText, null, () =>
            {
                Process.Start(new ProcessStartInfo(GitSyncManager.LiveSiteUrl) { UseShellExecute = true });
            }, 12, 36);
            liveGhBtn.Margin = new Thickness(0, 0, 0, 7);
            sideStack.Children.Add(liveGhBtn);

            var pushNowBtn = MakeRoundedButton("Push to GitHub Now", _pal.BgPillPeach, _pal.AccentPeachText, _pal.BorderPeach, () =>
            {
                _gitSync.PushNow("Manual sync from desktop app");
            }, 12, 34);
            pushNowBtn.Margin = new Thickness(0, 0, 0, 7);
            sideStack.Children.Add(pushNowBtn);

            var openWebBtn = MakeRoundedButton("Open Local Preview ↗", _pal.BgInput, _pal.TextPrimary, _pal.BorderStrong, () => OpenWebsiteInBrowser(), 12, 34);
            openWebBtn.Margin = new Thickness(0, 0, 0, 7);
            sideStack.Children.Add(openWebBtn);

            var appWinBtn = MakeRoundedButton("Open Web App View (Edge)", _pal.BgInput, _pal.TextPrimary, _pal.BorderStrong, () => OpenWebAppWindow(), 12, 34);
            appWinBtn.Margin = new Thickness(0, 0, 0, 7);
            sideStack.Children.Add(appWinBtn);

            var zipBtn = MakeRoundedButton("Export Full Backup (.zip)", _pal.BgInput, _pal.TextPrimary, _pal.BorderStrong, () => ExportZipBackup(), 12, 34);
            zipBtn.Margin = new Thickness(0, 0, 0, 7);
            sideStack.Children.Add(zipBtn);

            var fldBtn = MakeRoundedButton("Open Uploads Folder", _pal.BgInput, _pal.TextPrimary, _pal.Border, () => OpenUploadsFolder(), 12, 34);
            sideStack.Children.Add(fldBtn);

            sideCard.Child = sideStack;
            Grid.SetColumn(sideCard, 2);
            dash.Children.Add(sideCard);

            bodyStack.Children.Add(dash);
            scroll.Content = bodyStack;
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
                    Color = _isDark ? Colors.Black : Color.FromRgb(25, 42, 78),
                    BlurRadius = _isDark ? 24 : 18,
                    ShadowDepth = 3,
                    Opacity = _isDark ? 0.35 : 0.06
                }
            };
        }

        private StackPanel MakeSectionHeader(string title, string icon, bool peach)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(new Border
            {
                Width = 26, Height = 26, CornerRadius = new CornerRadius(7),
                Background = peach ? _pal.BgBadgePeach : _pal.BgBadgeBlue,
                Margin = new Thickness(0, 0, 9, 0),
                Child = new TextBlock
                {
                    Text = icon, FontSize = 13, FontWeight = FontWeights.Bold,
                    Foreground = peach ? _pal.AccentPeachText : _pal.AccentBlue,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
                }
            });
            row.Children.Add(new TextBlock { Text = title, FontSize = 15, FontWeight = FontWeights.Bold, Foreground = _pal.TextPrimary, VerticalAlignment = VerticalAlignment.Center });
            return row;
        }

        private void RefreshData()
        {
            VaultData v = _store.Load();
            var sortedSems = GetSortedSemesters(v);

            // Populate sidebar semester dropdown
            _suppressFilterEvents = true;
            var semOpts = new List<KeyValuePair<string, string>>();
            semOpts.Add(new KeyValuePair<string, string>("ALL", "All Semesters"));
            foreach (var s in sortedSems) semOpts.Add(new KeyValuePair<string, string>(s.id, s.term + " " + s.year + (string.IsNullOrEmpty(s.label) ? "" : " — " + s.label)));
            _sidebarSemCombo.ItemsSource = semOpts;
            _sidebarSemCombo.DisplayMemberPath = "Value";
            _sidebarSemCombo.SelectedValuePath = "Key";
            if (_semFilter != "ALL" && !sortedSems.Any(s => s.id == _semFilter)) _semFilter = "ALL";
            _sidebarSemCombo.SelectedValue = _semFilter;
            _suppressFilterEvents = false;

            // Sidebar category table
            var scopeFiles = _semFilter == "ALL" ? v.files : v.files.Where(f => f.semesterId == _semFilter).ToList();
            _sidebarCatPanel.Children.Clear();

            var hdr = new Grid { Background = _pal.BgCardSubtle, Margin = new Thickness(12, 8, 12, 8) };
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(74) });
            hdr.Children.Add(new TextBlock { Text = "CATEGORY", FontSize = 10, FontWeight = FontWeights.Bold, Foreground = _pal.TextMuted });
            var h2 = new TextBlock { Text = "FILES", FontSize = 10, FontWeight = FontWeights.Bold, Foreground = _pal.TextMuted, HorizontalAlignment = HorizontalAlignment.Center };
            Grid.SetColumn(h2, 1); hdr.Children.Add(h2);
            var h3 = new TextBlock { Text = "SIZE", FontSize = 10, FontWeight = FontWeights.Bold, Foreground = _pal.TextMuted, HorizontalAlignment = HorizontalAlignment.Right };
            Grid.SetColumn(h3, 2); hdr.Children.Add(h3);
            _sidebarCatPanel.Children.Add(hdr);

            foreach (var cat in VaultConstants.Categories)
            {
                var catFiles = scopeFiles.Where(f => f.category == cat).ToList();
                long sz = catFiles.Sum(f => f.size);
                bool active = _catFilter == cat;

                var rowBorder = new Border
                {
                    Background = active ? _pal.BgBadgeBlue : Brushes.Transparent,
                    BorderBrush = _pal.Border, BorderThickness = new Thickness(0, 1, 0, 0),
                    Padding = new Thickness(12, 8, 12, 8), Cursor = Cursors.Hand
                };
                string capturedCat = cat;
                rowBorder.MouseLeftButtonUp += (s, e) =>
                {
                    _catFilter = _catFilter == capturedCat ? "ALL" : capturedCat;
                    _suppressFilterEvents = true;
                    _catFilterCombo.SelectedItem = _catFilter;
                    _suppressFilterEvents = false;
                    RefreshData();
                };
                var rg = new Grid();
                rg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                rg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });
                rg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(74) });
                rg.Children.Add(new TextBlock { Text = cat, FontSize = 12, Foreground = active ? _pal.AccentBlue : _pal.TextSecondary, FontWeight = active ? FontWeights.Bold : FontWeights.Normal });
                var c2 = new TextBlock { Text = catFiles.Count.ToString(), FontSize = 12, FontWeight = FontWeights.Bold, Foreground = _pal.TextPrimary, HorizontalAlignment = HorizontalAlignment.Center };
                Grid.SetColumn(c2, 1); rg.Children.Add(c2);
                var c3 = new TextBlock { Text = VaultConstants.FormatBytes(sz), FontSize = 11.5, Foreground = _pal.TextMuted, HorizontalAlignment = HorizontalAlignment.Right };
                Grid.SetColumn(c3, 2); rg.Children.Add(c3);
                rowBorder.Child = rg;
                _sidebarCatPanel.Children.Add(rowBorder);
            }

            long totalBytes = scopeFiles.Sum(f => f.size);
            _sidebarTotalSize.Text = VaultConstants.FormatBytes(totalBytes);
            double pct = Math.Min(1.0, Math.Max(scopeFiles.Count > 0 ? 0.08 : 0.03, totalBytes / (100.0 * 1024.0 * 1024.0)));
            _storageBarFill.Width = Math.Round(280 * pct);

            int semCount = _semFilter == "ALL" ? v.semesters.Count : 1;
            int crsCount = _semFilter == "ALL" ? v.courses.Count : v.courses.Count(c => c.semesterId == _semFilter);
            _sidebarSummaryText.Text = string.Format("{0} semester(s) · {1} course(s) · {2} file(s) synced locally.", semCount, crsCount, scopeFiles.Count);

            // Render semesters
            _semestersPanel.Children.Clear();
            var visibleSems = _semFilter == "ALL" ? sortedSems : sortedSems.Where(s => s.id == _semFilter).ToList();

            if (visibleSems.Count == 0)
            {
                var empty = new Border
                {
                    Background = _pal.BgCardSubtle, BorderBrush = _pal.BorderStrong, BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(12), Padding = new Thickness(24), Margin = new Thickness(0, 6, 0, 0)
                };
                var es = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
                es.Children.Add(new TextBlock { Text = "No semesters yet", FontWeight = FontWeights.Bold, FontSize = 15, Foreground = _pal.TextPrimary, HorizontalAlignment = HorizontalAlignment.Center });
                es.Children.Add(new TextBlock { Text = "Click + Semester to organize your university courses and files.", FontSize = 12.5, Foreground = _pal.TextMuted, Margin = new Thickness(0, 4, 0, 12) });
                es.Children.Add(MakeRoundedButton("+ Add First Semester", _pal.AccentPrimary, _pal.AccentPrimaryText, null, () => ShowSemesterDialog(null)));
                empty.Child = es;
                _semestersPanel.Children.Add(empty);
                return;
            }

            string q = (_searchQuery ?? "").Trim().ToLowerInvariant();
            bool filtering = !string.IsNullOrEmpty(q) || _catFilter != "ALL";

            foreach (var sem in visibleSems)
            {
                var semCourses = v.courses.Where(c => c.semesterId == sem.id).ToList();
                var semFiles = v.files.Where(f => f.semesterId == sem.id).ToList();
                var semBox = new Border
                {
                    Background = _pal.BgCard, BorderBrush = _pal.Border, BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(14), Padding = new Thickness(16), Margin = new Thickness(0, 0, 0, 16)
                };
                var sbStack = new StackPanel();

                // Semester top row
                var stRow = new Grid { Margin = new Thickness(0, 0, 0, 12) };
                stRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                stRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var badges = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                badges.Children.Add(MakeChip(sem.term, _pal.BgInput, _pal.TextPrimary, _pal.BorderStrong, true));
                badges.Children.Add(MakeChip(sem.year.ToString(), _pal.BgCard, _pal.TextPrimary, _pal.Border, false));
                badges.Children.Add(MakeChip((string.IsNullOrEmpty(sem.label) ? "" : sem.label + " · ") + semCourses.Count + " courses", _pal.BgBadgeBlue, _pal.AccentBlue, null, false));
                stRow.Children.Add(badges);

                var sActs = new StackPanel { Orientation = Orientation.Horizontal };
                SemesterItem capturedSem = sem;
                var editSem = MakeRoundedButton("Edit", _pal.BgInput, _pal.TextSecondary, _pal.Border, () => ShowSemesterDialog(capturedSem), 10, 28);
                editSem.Margin = new Thickness(0, 0, 6, 0);
                sActs.Children.Add(editSem);
                sActs.Children.Add(MakeRoundedButton("Delete", _pal.DangerBg, _pal.Danger, _pal.DangerBorder, () =>
                {
                    if (MessageBox.Show("Delete " + capturedSem.term + " " + capturedSem.year + " and all courses/files inside it?", "Confirm Delete", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
                        _store.DeleteSemester(capturedSem.id);
                }, 10, 28));
                Grid.SetColumn(sActs, 1);
                stRow.Children.Add(sActs);
                sbStack.Children.Add(stRow);

                // Courses
                foreach (var crs in semCourses)
                {
                    var allCrsFiles = semFiles.Where(f => f.courseId == crs.id).ToList();
                    var visFiles = allCrsFiles.Where(f =>
                    {
                        if (_catFilter != "ALL" && f.category != _catFilter) return false;
                        if (!string.IsNullOrEmpty(q))
                        {
                            string hay = ((f.title ?? "") + " " + (f.originalName ?? "") + " " + (f.notes ?? "") + " " + (f.category ?? "") + " " + crs.code + " " + crs.title).ToLowerInvariant();
                            if (!hay.Contains(q)) return false;
                        }
                        return true;
                    }).ToList();

                    bool crsMatches = string.IsNullOrEmpty(q) || (crs.code + " " + crs.title + " " + crs.faculty).ToLowerInvariant().Contains(q);
                    if (filtering && visFiles.Count == 0 && (!crsMatches || _catFilter != "ALL")) continue;

                    bool expanded = filtering || _expandedCourses.Contains(crs.id);
                    CourseItem capturedCrs = crs;

                    var crsBorder = new Border
                    {
                        BorderBrush = expanded ? _pal.BorderStrong : _pal.Border,
                        BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(11),
                        Background = _pal.BgCard, Margin = new Thickness(0, 0, 0, 9), ClipToBounds = true
                    };
                    var crsStack = new StackPanel();

                    // Course header row
                    var cHeader = new Border { Background = _pal.BgCardSubtle, Padding = new Thickness(12, 9, 10, 9), Cursor = Cursors.Hand };
                    cHeader.MouseLeftButtonUp += (s, e) =>
                    {
                        if (_expandedCourses.Contains(capturedCrs.id)) _expandedCourses.Remove(capturedCrs.id);
                        else _expandedCourses.Add(capturedCrs.id);
                        RefreshData();
                    };

                    var cg = new Grid();
                    cg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    cg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(60) });
                    cg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                    var cmLeft = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                    cmLeft.Children.Add(new TextBlock { Text = expanded ? "▾" : "▸", Foreground = _pal.TextMuted, FontSize = 12, Width = 16, VerticalAlignment = VerticalAlignment.Center });
                    cmLeft.Children.Add(MakeChip(crs.code, _pal.BgBadgeBlue, _pal.AccentBlue, null, true));
                    var ctWrap = new StackPanel { Margin = new Thickness(4, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                    ctWrap.Children.Add(new TextBlock { Text = crs.title, FontWeight = FontWeights.Bold, FontSize = 13, Foreground = _pal.TextPrimary });
                    string subLine = (crs.credits > 0 ? crs.credits + " CR" : "") + (string.IsNullOrEmpty(crs.section) ? "" : " · " + crs.section) + (string.IsNullOrEmpty(crs.faculty) ? "" : " · " + crs.faculty);
                    if (!string.IsNullOrEmpty(subLine)) ctWrap.Children.Add(new TextBlock { Text = subLine.Trim(' ', '·'), FontSize = 11, Foreground = _pal.TextMuted });
                    cmLeft.Children.Add(ctWrap);
                    cg.Children.Add(cmLeft);

                    var fileCountTb = new TextBlock { Text = allCrsFiles.Count + " file(s)", FontSize = 11.5, Foreground = _pal.TextSecondary, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
                    Grid.SetColumn(fileCountTb, 1);
                    cg.Children.Add(fileCountTb);

                    var cActs = new StackPanel { Orientation = Orientation.Horizontal };
                    var upCrsBtn = MakeRoundedButton("+ File", _pal.BgBadgeBlue, _pal.AccentBlue, null, () => ShowUploadDialog(capturedSem.id, capturedCrs.id, null), 9, 26);
                    upCrsBtn.Margin = new Thickness(0, 0, 5, 0);
                    cActs.Children.Add(upCrsBtn);
                    var edCrsBtn = MakeRoundedButton("Edit", _pal.BgCard, _pal.TextSecondary, _pal.Border, () => ShowCourseDialog(capturedCrs, capturedSem.id), 9, 26);
                    edCrsBtn.Margin = new Thickness(0, 0, 5, 0);
                    cActs.Children.Add(edCrsBtn);
                    var delCrsBtn = MakeRoundedButton("×", _pal.DangerBg, _pal.Danger, _pal.DangerBorder, () =>
                    {
                        if (MessageBox.Show("Delete course " + capturedCrs.code + " and all its uploaded files?", "Confirm Delete", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
                            _store.DeleteCourse(capturedCrs.id);
                    }, 9, 26);
                    cActs.Children.Add(delCrsBtn);
                    Grid.SetColumn(cActs, 2);
                    cg.Children.Add(cActs);

                    cHeader.Child = cg;
                    crsStack.Children.Add(cHeader);

                    // Files list
                    if (expanded)
                    {
                        var filesWrap = new Border { BorderBrush = _pal.Border, BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(8, 6, 8, 6), Background = _pal.BgCard };
                        var fs = new StackPanel();
                        if (visFiles.Count == 0)
                        {
                            fs.Children.Add(new TextBlock
                            {
                                Text = filtering ? "No matching files." : "No files yet — click + File or drag & drop files here.",
                                FontSize = 12, Foreground = _pal.TextMuted, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 8)
                            });
                        }
                        else
                        {
                            foreach (var f in visFiles)
                            {
                                FileItem capturedFile = f;
                                var fRow = new Border { Padding = new Thickness(8, 7, 6, 7), CornerRadius = new CornerRadius(8), Background = Brushes.Transparent };
                                fRow.MouseEnter += (s, e) => { fRow.Background = _pal.BgCardSubtle; };
                                fRow.MouseLeave += (s, e) => { fRow.Background = Brushes.Transparent; };

                                var fg = new Grid();
                                fg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                                fg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
                                fg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(70) });
                                fg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                                var fl = new StackPanel { Orientation = Orientation.Horizontal, Cursor = Cursors.Hand };
                                fl.MouseLeftButtonUp += (s, e) => OpenFileNative(capturedFile);
                                string ext = (System.IO.Path.GetExtension(f.originalName ?? "") ?? "").TrimStart('.').ToUpperInvariant();
                                if (ext.Length > 4) ext = ext.Substring(0, 4);
                                fl.Children.Add(new Border
                                {
                                    Width = 34, Height = 30, CornerRadius = new CornerRadius(7),
                                    Background = ext == "PDF" ? _pal.DangerBg : _pal.BgBadgeBlue,
                                    Margin = new Thickness(0, 0, 9, 0),
                                    Child = new TextBlock { Text = string.IsNullOrEmpty(ext) ? "FILE" : ext, FontSize = 9, FontWeight = FontWeights.ExtraBold, Foreground = ext == "PDF" ? _pal.Danger : _pal.AccentBlue, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
                                });
                                var fm = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                                fm.Children.Add(new TextBlock { Text = (f.pinned ? "★ " : "") + (string.IsNullOrEmpty(f.title) ? f.originalName : f.title), FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = _pal.TextPrimary });
                                fm.Children.Add(new TextBlock { Text = f.originalName + (string.IsNullOrEmpty(f.notes) ? "" : " · " + f.notes), FontSize = 11, Foreground = _pal.TextMuted });
                                fl.Children.Add(fm);
                                fg.Children.Add(fl);

                                var catLbl = new TextBlock { Text = f.category, FontSize = 11, Foreground = _pal.TextSecondary, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
                                Grid.SetColumn(catLbl, 1); fg.Children.Add(catLbl);

                                var szLbl = new TextBlock { Text = VaultConstants.FormatBytes(f.size), FontSize = 11, Foreground = _pal.TextMuted, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 8, 0) };
                                Grid.SetColumn(szLbl, 2); fg.Children.Add(szLbl);

                                var fActs = new StackPanel { Orientation = Orientation.Horizontal };
                                var pinBtn = MakeRoundedButton(f.pinned ? "★" : "☆", f.pinned ? _pal.BgPillPeach : _pal.BgCard, f.pinned ? _pal.AccentPeachText : _pal.TextMuted, f.pinned ? _pal.BorderPeach : _pal.Border, () =>
                                {
                                    _store.UpdateFile(capturedFile.id, null, null, null, null, null, null, !capturedFile.pinned);
                                }, 7, 25);
                                pinBtn.Margin = new Thickness(0, 0, 4, 0);
                                fActs.Children.Add(pinBtn);

                                var opBtn = MakeRoundedButton("Open", _pal.BgCard, _pal.TextPrimary, _pal.Border, () => OpenFileNative(capturedFile), 8, 25);
                                opBtn.Margin = new Thickness(0, 0, 4, 0);
                                fActs.Children.Add(opBtn);

                                var rvBtn = MakeRoundedButton("Folder", _pal.BgCard, _pal.TextSecondary, _pal.Border, () => RevealFileNative(capturedFile), 7, 25);
                                rvBtn.Margin = new Thickness(0, 0, 4, 0);
                                fActs.Children.Add(rvBtn);

                                var edBtn = MakeRoundedButton("Edit", _pal.BgCard, _pal.TextSecondary, _pal.Border, () => ShowEditFileDialog(capturedFile), 8, 25);
                                edBtn.Margin = new Thickness(0, 0, 4, 0);
                                fActs.Children.Add(edBtn);

                                var dlBtn = MakeRoundedButton("Del", _pal.DangerBg, _pal.Danger, _pal.DangerBorder, () =>
                                {
                                    if (MessageBox.Show("Permanently delete \"" + capturedFile.originalName + "\" from disk?", "Confirm Delete", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
                                        _store.DeleteFile(capturedFile.id);
                                }, 8, 25);
                                fActs.Children.Add(dlBtn);
                                Grid.SetColumn(fActs, 3);
                                fg.Children.Add(fActs);

                                fRow.Child = fg;
                                fs.Children.Add(fRow);
                            }
                        }
                        filesWrap.Child = fs;
                        crsStack.Children.Add(filesWrap);
                    }

                    crsBorder.Child = crsStack;
                    sbStack.Children.Add(crsBorder);
                }

                // Centered action buttons (matches screenshot!)
                var centerBtns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 8) };
                var addCrsBtn = MakeRoundedButton("+ Add course", _pal.BgCard, _pal.TextPrimary, _pal.BorderStrong, () => ShowCourseDialog(null, capturedSem.id), 16, 32);
                addCrsBtn.Margin = new Thickness(0, 0, 10, 0);
                centerBtns.Children.Add(addCrsBtn);
                centerBtns.Children.Add(MakeRoundedButton("+ Upload material", _pal.BgPillPeach, _pal.AccentPeachText, _pal.BorderPeach, () => ShowUploadDialog(capturedSem.id, null, null), 16, 32));
                sbStack.Children.Add(centerBtns);

                // Bottom metrics bar
                var metrics = new Border { BorderBrush = _pal.Border, BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 10, 0, 0), Margin = new Thickness(0, 4, 0, 0) };
                var mg = new Grid();
                for (int i = 0; i < 4; i++) mg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                long semBytes = semFiles.Sum(f => f.size);
                AddMetric(mg, 0, "Courses", semCourses.Count.ToString(), false);
                AddMetric(mg, 1, "Total Files", semFiles.Count.ToString(), false);
                AddMetric(mg, 2, "Slides & Notes", semFiles.Count(f => f.category == "Lecture Slides" || f.category == "Notes").ToString(), false);
                AddMetric(mg, 3, "Storage Used", VaultConstants.FormatBytes(semBytes), true);
                metrics.Child = mg;
                sbStack.Children.Add(metrics);

                semBox.Child = sbStack;
                _semestersPanel.Children.Add(semBox);
            }
        }

        private void AddMetric(Grid g, int col, string label, string val, bool accent)
        {
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = label, FontSize = 11, Foreground = _pal.TextMuted });
            sp.Children.Add(new TextBlock { Text = val, FontSize = 14, FontWeight = FontWeights.Bold, Foreground = accent ? _pal.AccentBlue : _pal.TextPrimary });
            Grid.SetColumn(sp, col);
            g.Children.Add(sp);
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
                Child = new TextBlock { Text = text, FontSize = 11.5, FontWeight = bold ? FontWeights.Bold : FontWeights.SemiBold, Foreground = fg }
            };
        }

        // Native actions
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

            sp.Children.Add(DialogLabel("Year"));
            var yearTb = DialogInput(isEdit ? existing.year.ToString() : DateTime.Now.Year.ToString());
            sp.Children.Add(yearTb);

            sp.Children.Add(DialogLabel("Label / Note (optional)"));
            var labelTb = DialogInput(isEdit ? existing.label : "");
            sp.Children.Add(labelTb);

            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
            var cancel = MakeRoundedButton("Cancel", _pal.BgInput, _pal.TextPrimary, _pal.Border, () => w.Close(), 14, 34);
            cancel.Margin = new Thickness(0, 0, 8, 0);
            btns.Children.Add(cancel);
            btns.Children.Add(MakeRoundedButton(isEdit ? "Save Changes" : "Create Semester", _pal.AccentPrimary, _pal.AccentPrimaryText, null, () =>
            {
                int yr;
                if (!int.TryParse(yearTb.Text.Trim(), out yr) || yr < 2000 || yr > 2100)
                {
                    MessageBox.Show("Enter a valid year (2000 - 2100).", "Validation");
                    return;
                }
                if (isEdit) _store.UpdateSemester(existing.id, termCb.SelectedItem.ToString(), yr, labelTb.Text);
                else _store.AddSemester(termCb.SelectedItem.ToString(), yr, labelTb.Text);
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
                ItemsSource = sems.Select(s => new KeyValuePair<string, string>(s.id, s.term + " " + s.year)).ToList(),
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
                ItemsSource = sems.Select(s => new KeyValuePair<string, string>(s.id, s.term + " " + s.year)).ToList(),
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
                ItemsSource = sems.Select(s => new KeyValuePair<string, string>(s.id, s.term + " " + s.year)).ToList(),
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
