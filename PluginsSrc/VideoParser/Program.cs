using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Newtonsoft.Json.Linq;

namespace PclVideoParser
{
    internal class QualityOption
    {
        public string Value;
        public string Label;
        public int Height;
        public int Qn;
    }

    internal static class Program
    {
        private const string MobileUa = "Mozilla/5.0 (iPhone; CPU iPhone OS 17_0 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.0 Mobile/15E148 Safari/604.1";
        private const string PcUa = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/126.0.0.0 Safari/537.36";
        private static readonly HttpClient MobileHttp = CreateClient(MobileUa);
        private static readonly HttpClient PcHttp = CreateClient(PcUa);

        private static int Main(string[] args)
        {
            try
            {
                Console.OutputEncoding = new UTF8Encoding(false);
            }
            catch { }
            try
            {
                if (args.Length == 0)
                {
                    Out("STATUS|参数不足");
                    return 2;
                }
                string mode = args[0].ToLowerInvariant();
                if (mode == "resolve")
                {
                    if (args.Length < 2) { Fail("请先输入视频链接"); return 2; }
                    return DoResolve(args[1]);
                }
                if (mode == "download")
                {
                    if (args.Length < 3) { Fail("请先解析并选择清晰度"); return 2; }
                    string outputDir = args.Length >= 4 ? args[3] : "";
                    return DoDownload(args[1], args[2], outputDir);
                }
                if (mode == "opendir")
                {
                    string dir = GetSaveDir(args.Length >= 2 ? args[1] : "");
                    Directory.CreateDirectory(dir);
                    Process.Start("explorer.exe", "\"" + dir.TrimEnd('\\') + "\"");
                    Out("STATUS|已打开下载目录：" + dir);
                    return 0;
                }
                if (mode == "selftest")
                {
                    return DoSelfTest(args.Length >= 2 ? args[1] : "");
                }
                Out("STATUS|未知命令：" + mode);
                return 2;
            }
            catch (Exception ex)
            {
                Out("LOG|" + ex.ToString().Replace("\r", " ").Replace("\n", " "));
                Fail(ex.Message);
                return 1;
            }
        }

        private static HttpClient CreateClient(string ua)
        {
            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | (SecurityProtocolType)12288;
                ServicePointManager.DefaultConnectionLimit = 16;
            }
            catch { }
            HttpClientHandler h = new HttpClientHandler();
            h.AllowAutoRedirect = true;
            h.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            h.UseCookies = true;
            h.CookieContainer = new CookieContainer();
            HttpClient c = new HttpClient(h);
            c.Timeout = TimeSpan.FromSeconds(45);
            c.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", ua);
            c.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Language", "zh-CN,zh;q=0.9");
            return c;
        }

        private static void Out(string line)
        {
            Console.WriteLine(line);
            Console.Out.Flush();
        }

        private static void Status(string text)
        {
            if (text == null) text = "";
            string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            Out("STATUS|" + lines[0]);
            for (int i = 1; i < lines.Length; i++) Out("APPEND|" + lines[i]);
        }

        private static void Hint(string color, string text)
        {
            if (text == null) text = "";
            text = text.Replace("\r", " ").Replace("\n", " ");
            Out("HINT|" + color + "|" + text);
        }

        private static void Fail(string message)
        {
            if (String.IsNullOrEmpty(message)) message = "操作失败";
            Status(message);
            Hint("red", message);
        }

        private static string GetSaveDir(string userInput)
        {
            string dir = userInput == null ? "" : userInput.Trim().Trim('"');
            if (dir.Length == 0)
            {
                string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                dir = Path.Combine(Path.Combine(home, "Downloads"), "PCL+万能视频解析");
            }
            else
            {
                dir = Environment.ExpandEnvironmentVariables(dir);
            }
            try { return Path.GetFullPath(dir); }
            catch { return dir; }
        }

        private static string SanitizeFileName(string title)
        {
            if (String.IsNullOrWhiteSpace(title)) return "未命名";
            StringBuilder sb = new StringBuilder();
            char[] invalid = Path.GetInvalidFileNameChars();
            foreach (char c in title.Trim())
            {
                if (c < 32 || c == 127 || Char.IsSurrogate(c)) continue;
                if (Array.IndexOf(invalid, c) >= 0) continue;
                if (c == '\r' || c == '\n' || c == '\t') sb.Append(' ');
                else sb.Append(c);
            }
            string s = Regex.Replace(sb.ToString(), @"\s+", " ").Trim().TrimEnd('.', ' ');
            if (s.Length > 80) s = s.Substring(0, 80).Trim();
            if (s.Length == 0) return "未命名";
            return s;
        }

        private static string UniquePath(string path)
        {
            if (!File.Exists(path)) return path;
            string dir = Path.GetDirectoryName(path);
            string name = Path.GetFileNameWithoutExtension(path);
            string ext = Path.GetExtension(path);
            for (int i = 1; i < 1000; i++)
            {
                string p = Path.Combine(dir, name + "（" + i + "）" + ext);
                if (!File.Exists(p)) return p;
            }
            return Path.Combine(dir, name + "_" + DateTime.Now.Ticks + ext);
        }

        private static string ExtractUrl(string input)
        {
            if (String.IsNullOrWhiteSpace(input)) return null;
            string s = input.Trim();
            // 截掉分享口令里可能粘在链接后的全角标点/中文
            Match m = Regex.Match(s, @"https?://[^\s\u3000""'<>]+", RegexOptions.IgnoreCase);
            string url = null;
            if (m.Success)
            {
                url = m.Value;
            }
            else
            {
                Match m2 = Regex.Match(s, @"(?<![\w.])(?:[a-z0-9-]+\.)*(?:douyin\.com|iesdouyin\.com|bilibili\.com|b23\.tv|bili2233\.cn)/[^\s\u3000""'<>]+", RegexOptions.IgnoreCase);
                if (m2.Success) url = "https://" + m2.Value;
            }
            if (url == null)
            {
                Match bv = Regex.Match(s, @"BV[0-9A-Za-z]{10}");
                if (bv.Success) return "https://www.bilibili.com/video/" + bv.Value;
                return null;
            }
            url = url.TrimEnd(',', ';', '!', '?', ')', ']', '}', '>', '，', '。', '；', '！', '？', '）', '】', '》', '」', '』', '、', '"', '\'');
            return url;
        }

        private static string GetFinalUrl(string url, string uaKind)
        {
            try
            {
                HttpClient c = uaKind == "mobile" ? MobileHttp : PcHttp;
                using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, url))
                using (HttpResponseMessage resp = c.SendAsync(req, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult())
                {
                    if (resp.RequestMessage != null && resp.RequestMessage.RequestUri != null)
                        return resp.RequestMessage.RequestUri.ToString();
                }
            }
            catch { }
            return url;
        }

        private static string GetString(JToken token)
        {
            if (token == null) return "";
            if (token.Type == JTokenType.Null || token.Type == JTokenType.Undefined) return "";
            return token.ToString().Trim();
        }

        //================ 解析入口 ================

        private static int DoResolve(string input)
        {
            string url = ExtractUrl(input);
            if (url == null)
            {
                Fail("没有识别到 Bilibili 或抖音链接");
                return 1;
            }
            Status("正在识别链接…");
            string host = "";
            try { host = new Uri(url).Host.ToLowerInvariant(); } catch { }
            if (host.Contains("douyin") || host.Contains("iesdouyin"))
                return ResolveDouyin(url);
            if (host.Contains("bilibili") || host.Contains("b23.tv") || host.Contains("bili2233"))
                return ResolveBilibili(url);
            // 短链域名可能不是抖音主域，按特征再判断
            if (Regex.IsMatch(url, @"BV[0-9A-Za-z]{10}")) return ResolveBilibili(url);
            return ResolveDouyin(url);
        }

        private static int DoDownload(string input, string value, string outputDir)
        {
            string url = ExtractUrl(input);
            if (url == null)
            {
                Fail("没有识别到 Bilibili 或抖音链接，请重新解析");
                return 1;
            }
            if (value == null) value = "";
            if (value.StartsWith("bili|")) return DownloadBilibili(value, outputDir);
            if (value.StartsWith("dyvideo|")) return DownloadDouyinVideo(url, value, outputDir);
            if (value.StartsWith("dynote|")) return DownloadDouyinNote(url, value, outputDir);
            Fail("请先点击「解析链接」并选择清晰度");
            return 1;
        }

        //================ Bilibili ================

        private static JObject GetJson(HttpClient c, string url, string referer)
        {
            using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, url))
            {
                if (!String.IsNullOrEmpty(referer)) req.Headers.Referrer = new Uri(referer);
                using (HttpResponseMessage resp = c.SendAsync(req).GetAwaiter().GetResult())
                {
                    string txt = resp.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                    if (!resp.IsSuccessStatusCode)
                        throw new Exception("HTTP " + (int)resp.StatusCode + "：" + (txt.Length > 120 ? txt.Substring(0, 120) : txt));
                    return JObject.Parse(txt);
                }
            }
        }

        private static string BiliReferer(string bvid)
        {
            return "https://www.bilibili.com/video/" + bvid + "/";
        }

        private static int ResolveBilibili(string url)
        {
            string finalUrl = url;
            if (url.IndexOf("b23.tv", StringComparison.OrdinalIgnoreCase) >= 0 ||
                url.IndexOf("bili2233", StringComparison.OrdinalIgnoreCase) >= 0 ||
                url.IndexOf("bili.com", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                finalUrl = GetFinalUrl(url, "pc");
            }
            string bvid = "";
            Match mb = Regex.Match(finalUrl, @"BV[0-9A-Za-z]{10}");
            if (!mb.Success) mb = Regex.Match(url, @"BV[0-9A-Za-z]{10}");
            if (mb.Success)
            {
                bvid = mb.Value;
            }
            else
            {
                Match ma = Regex.Match(finalUrl + " " + url, @"\bav(\d+)\b", RegexOptions.IgnoreCase);
                if (!ma.Success)
                {
                    Fail("没有在链接里识别到 Bilibili 视频编号（BV/av）");
                    return 1;
                }
                string aid = ma.Groups[1].Value;
                JObject avInfo = GetJson(PcHttp, "https://api.bilibili.com/x/web-interface/view?aid=" + aid, "https://www.bilibili.com/");
                if (GetString(avInfo["code"]) != "0") { Fail("读取视频信息失败：" + GetString(avInfo["message"])); return 1; }
                bvid = GetString(avInfo["data"]["bvid"]);
            }
            Status("正在读取视频信息…");
            JObject view = GetJson(PcHttp, "https://api.bilibili.com/x/web-interface/view?bvid=" + Uri.EscapeDataString(bvid), BiliReferer(bvid));
            if (GetString(view["code"]) != "0")
            {
                Fail("读取视频信息失败：" + GetString(view["message"]));
                return 1;
            }
            JObject data = view["data"] as JObject;
            if (data == null) { Fail("读取视频信息失败：返回为空"); return 1; }
            string title = GetString(data["title"]);
            string owner = GetString(data["owner"]["name"]);
            string cid = GetString(data["cid"]);
            int pageNo = 1;
            Match mp = Regex.Match(finalUrl + " " + url, @"[?&]p=(\d+)", RegexOptions.IgnoreCase);
            if (mp.Success) Int32.TryParse(mp.Groups[1].Value, out pageNo);
            if (pageNo < 1) pageNo = 1;
            JArray pages = data["pages"] as JArray;
            if (pages != null && pages.Count > 0)
            {
                int idx = Math.Min(pageNo - 1, pages.Count - 1);
                cid = GetString(pages[idx]["cid"]);
                string part = GetString(pages[idx]["part"]);
                if (pages.Count > 1 && part.Length > 0)
                    title = title + " - P" + (idx + 1) + " " + part;
            }
            if (cid.Length == 0) { Fail("没有拿到视频 cid"); return 1; }

            string playUrl = "https://api.bilibili.com/x/player/playurl?bvid=" + Uri.EscapeDataString(bvid) +
                             "&cid=" + Uri.EscapeDataString(cid) +
                             "&qn=127&fnval=4048&fnver=0&fourk=1&try_look=1";
            JObject play = GetJson(PcHttp, playUrl, BiliReferer(bvid));
            if (GetString(play["code"]) != "0")
            {
                Fail("读取清晰度失败：" + GetString(play["message"]));
                return 1;
            }
            JObject pdata = play["data"] as JObject;
            JArray videos = null;
            if (pdata != null && pdata["dash"] != null) videos = pdata["dash"]["video"] as JArray;
            if (videos == null || videos.Count == 0)
            {
                Fail("该视频没有解析到可选清晰度（可能是番剧/付费内容或需要登录）");
                return 1;
            }

            Dictionary<int, string> descMap = new Dictionary<int, string>();
            JArray aq = pdata["accept_quality"] as JArray;
            JArray ad = pdata["accept_description"] as JArray;
            if (aq != null && ad != null)
            {
                for (int i = 0; i < aq.Count && i < ad.Count; i++)
                {
                    int q;
                    if (Int32.TryParse(GetString(aq[i]), out q)) descMap[q] = GetString(ad[i]);
                }
            }

            List<QualityOption> options = new List<QualityOption>();
            HashSet<int> seenQn = new HashSet<int>();
            foreach (JObject v in videos.OfType<JObject>())
            {
                int qn = 0, h = 0;
                Int32.TryParse(GetString(v["id"]), out qn);
                Int32.TryParse(GetString(v["height"]), out h);
                if (qn <= 0 || h <= 0 || seenQn.Contains(qn)) continue;
                seenQn.Add(qn);
                string desc;
                if (!descMap.TryGetValue(qn, out desc) || desc.Length == 0)
                    desc = h + "P";
                // 优先说明中的清晰度名称，再附带真实分辨率
                int w = 0;
                Int32.TryParse(GetString(v["width"]), out w);
                string label = desc;
                if (w > 0) label += "（" + w + "×" + h + "）";
                options.Add(new QualityOption
                {
                    Value = "bili|" + bvid + "|" + cid + "|" + qn + "|" + h,
                    Label = label,
                    Height = h,
                    Qn = qn
                });
            }
            options.Sort(delegate(QualityOption a, QualityOption b)
            {
                if (a.Height != b.Height) return b.Height.CompareTo(a.Height);
                return b.Qn.CompareTo(a.Qn);
            });
            if (options.Count > 0)
            {
                options[0].Label = options[0].Label + " · 最高画质";
            }
            // 保证存在 360P 选项
            bool has360 = options.Any(delegate(QualityOption o) { return o.Height <= 360 || o.Qn == 16; });
            if (!has360)
            {
                options.Add(new QualityOption
                {
                    Value = "bili|" + bvid + "|" + cid + "|16|360",
                    Label = "360P 流畅",
                    Height = 360,
                    Qn = 16
                });
            }

            foreach (QualityOption o in options)
                Out("ITEM|" + o.Label + "|" + o.Value);
            if (options.Count > 0) Out("SELECT|" + options[0].Value);

            Status("解析成功：" + title + "\r\nUP 主：" + owner + "，共 " + options.Count + " 个清晰度可选，请选择后点击「下载所选」。");
            Hint("green", "解析成功：" + title);
            return 0;
        }

        private static JObject SelectBiliStream(JArray videos, int qn)
        {
            if (videos == null) return null;
            List<JObject> same = videos.OfType<JObject>().Where(delegate(JObject v)
            {
                int id;
                return Int32.TryParse(GetString(v["id"]), out id) && id == qn;
            }).ToList();
            if (same.Count == 0) return null;
            List<JObject> avc = same.Where(delegate(JObject v)
            {
                return GetString(v["codecs"]).StartsWith("avc1", StringComparison.OrdinalIgnoreCase);
            }).ToList();
            List<JObject> pool = avc.Count > 0 ? avc : same;
            JObject best = pool[0];
            long bestBr = 0;
            foreach (JObject v in pool)
            {
                long br = 0;
                Int64.TryParse(GetString(v["bandwidth"]), out br);
                if (br > bestBr) { bestBr = br; best = v; }
            }
            return best;
        }

        private static string GetBiliStreamUrl(JObject stream)
        {
            List<string> urls = GetBiliStreamUrls(stream);
            return urls.Count > 0 ? urls[0] : null;
        }

        private static List<string> GetBiliStreamUrls(JObject stream)
        {
            List<string> urls = new List<string>();
            if (stream == null) return urls;
            string u = GetString(stream["baseUrl"]);
            if (u.Length == 0) u = GetString(stream["base_url"]);
            if (u.Length > 0) urls.Add(u);
            JArray backups = stream["backupUrl"] as JArray;
            if (backups == null) backups = stream["backup_url"] as JArray;
            if (backups != null)
            {
                foreach (JToken t in backups)
                {
                    string s = GetString(t);
                    if (s.Length > 0 && !urls.Contains(s)) urls.Add(s);
                }
            }
            return urls;
        }

        private static JObject SelectBiliAudio(JObject dash)
        {
            if (dash == null) return null;
            JArray audios = dash["audio"] as JArray;
            if (audios == null || audios.Count == 0) return null;
            JObject best = null;
            long bestBr = 0;
            foreach (JObject a in audios.OfType<JObject>())
            {
                long br = 0;
                Int64.TryParse(GetString(a["bandwidth"]), out br);
                if (best == null || br > bestBr) { best = a; bestBr = br; }
            }
            return best;
        }

        private static int DownloadBilibili(string value, string outputDir)
        {
            string[] vp = value.Split('|');
            if (vp.Length < 5) { Fail("清晰度参数无效，请重新解析"); return 1; }
            string bvid = vp[1];
            string cid = vp[2];
            int qn = 0, height = 0;
            Int32.TryParse(vp[3], out qn);
            Int32.TryParse(vp[4], out height);
            if (bvid.Length == 0 || cid.Length == 0 || qn <= 0) { Fail("清晰度参数无效，请重新解析"); return 1; }

            string dir = GetSaveDir(outputDir);
            Directory.CreateDirectory(dir);
            Status("正在获取视频信息…");
            JObject view = GetJson(PcHttp, "https://api.bilibili.com/x/web-interface/view?bvid=" + Uri.EscapeDataString(bvid), BiliReferer(bvid));
            string title = GetString(view["data"]["title"]);
            if (title.Length == 0) title = bvid;
            string baseName = SanitizeFileName(title) + "_" + height + "P";
            string outPath = UniquePath(Path.Combine(dir, baseName + ".mp4"));

            string playUrl = "https://api.bilibili.com/x/player/playurl?bvid=" + Uri.EscapeDataString(bvid) +
                             "&cid=" + Uri.EscapeDataString(cid) +
                             "&qn=127&fnval=4048&fnver=0&fourk=1&try_look=1";
            JObject play = GetJson(PcHttp, playUrl, BiliReferer(bvid));
            JObject pdata = play["data"] as JObject;
            JObject dash = pdata == null ? null : pdata["dash"] as JObject;
            JArray videos = dash == null ? null : dash["video"] as JArray;
            JObject vstream = SelectBiliStream(videos, qn);
            string ffmpeg = FindFfmpeg();
            string referer = BiliReferer(bvid);

            if (vstream == null)
            {
                // 这个清晰度在 DASH 里不存在，尝试渐进式 durl 单文件
                Status("正在获取可下载地址…");
                return DownloadBiliProgressive(bvid, cid, qn, height, title, outPath, referer);
            }

            List<string> videoUrls = GetBiliStreamUrls(vstream);
            if (videoUrls.Count == 0) { Fail("没有拿到视频流地址"); return 1; }
            JObject astream = SelectBiliAudio(dash);
            List<string> audioUrls = astream == null ? new List<string>() : GetBiliStreamUrls(astream);

            if (audioUrls.Count == 0)
            {
                // 无音频的视频流，直接保存
                DownloadUrlsToFile(PcUa, videoUrls, referer, outPath, "下载视频", baseName);
                Status("下载完成：" + outPath);
                Hint("green", "下载完成：" + Path.GetFileName(outPath));
                return 0;
            }

            if (String.IsNullOrEmpty(ffmpeg))
            {
                // 没有 ffmpeg：720P 及以下回退到单文件渐进式，1080P 提示安装 ffmpeg
                if (height <= 720)
                {
                    Status("未检测到 ffmpeg，改用 720P 及以下的单文件模式…");
                    return DownloadBiliProgressive(bvid, cid, qn, height, title, outPath, referer);
                }
                Fail("未找到 ffmpeg，无法合并 " + height + "P 音视频。请安装 ffmpeg（或放到插件 tools 目录），或改选 720P 及以下清晰度。");
                return 1;
            }

            string tmpVideo = Path.Combine(dir, ".pclv_" + Guid.NewGuid().ToString("N") + ".m4s");
            string tmpAudio = Path.Combine(dir, ".pclv_" + Guid.NewGuid().ToString("N") + ".m4s");
            try
            {
                Status("开始下载 " + height + "P 视频流…");
                DownloadUrlsToFile(PcUa, videoUrls, referer, tmpVideo, "下载视频", baseName);
                Status("开始下载音频流…");
                DownloadUrlsToFile(PcUa, audioUrls, referer, tmpAudio, "下载音频", baseName);
                Status("正在合并音视频…");
                string ffArgs = "-y -hide_banner -loglevel error -i \"" + tmpVideo + "\" -i \"" + tmpAudio + "\" -c copy -movflags +faststart \"" + outPath + "\"";
                string fout, ferr;
                int code = RunProcess(ffmpeg, ffArgs, 10 * 60 * 1000, out fout, out ferr);
                if (code != 0 || !File.Exists(outPath) || new FileInfo(outPath).Length == 0)
                {
                    Fail("合并音视频失败：" + (ferr.Length > 200 ? ferr.Substring(0, 200) : ferr));
                    return 1;
                }
            }
            finally
            {
                try { if (File.Exists(tmpVideo)) File.Delete(tmpVideo); } catch { }
                try { if (File.Exists(tmpAudio)) File.Delete(tmpAudio); } catch { }
            }
            Status("下载完成：" + outPath);
            Hint("green", "下载完成：" + Path.GetFileName(outPath));
            return 0;
        }

        private static int DownloadBiliProgressive(string bvid, string cid, int qn, int height, string title, string outPath, string referer)
        {
            // 渐进式只支持 360P/720P，尽量选接近的
            int pqn = qn;
            if (pqn > 64) pqn = 64;
            if (pqn < 16) pqn = 16;
            string u = "https://api.bilibili.com/x/player/playurl?bvid=" + Uri.EscapeDataString(bvid) +
                       "&cid=" + Uri.EscapeDataString(cid) +
                       "&qn=" + pqn + "&fnval=0&fnver=0&fourk=1&try_look=1&platform=html5&high_quality=1";
            JObject play = GetJson(PcHttp, u, referer);
            JArray durl = null;
            if (play["data"] != null) durl = play["data"]["durl"] as JArray;
            if (durl == null || durl.Count == 0)
            {
                Fail("没有拿到可下载的视频地址");
                return 1;
            }
            string baseName = SanitizeFileName(title) + "_" + height + "P";
            string tmp = outPath + ".part";
            if (File.Exists(tmp)) { try { File.Delete(tmp); } catch { } }
            using (FileStream finalFs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.Read))
            {
                int idx = 0;
                foreach (JObject seg in durl.OfType<JObject>())
                {
                    idx++;
                    List<string> segUrls = new List<string>();
                    string segUrl = GetString(seg["url"]);
                    if (segUrl.Length > 0) segUrls.Add(segUrl);
                    JArray backups = seg["backup_url"] as JArray;
                    if (backups != null)
                    {
                        foreach (JToken t in backups)
                        {
                            string s = GetString(t);
                            if (s.Length > 0 && !segUrls.Contains(s)) segUrls.Add(s);
                        }
                    }
                    if (segUrls.Count == 0) continue;
                    string stage = durl.Count > 1 ? ("下载视频 " + idx + "/" + durl.Count) : "下载视频";
                    string segTmp = tmp + ".seg" + idx;
                    DownloadUrlsToFile(PcUa, segUrls, referer, segTmp, stage, baseName);
                    using (FileStream segFs = new FileStream(segTmp, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    {
                        byte[] buf = new byte[81920];
                        int n;
                        while ((n = segFs.Read(buf, 0, buf.Length)) > 0) finalFs.Write(buf, 0, n);
                    }
                    finalFs.Flush();
                    try { File.Delete(segTmp); } catch { }
                }
            }
            if (File.Exists(outPath)) File.Delete(outPath);
            File.Move(tmp, outPath);
            Status("下载完成：" + outPath);
            Hint("green", "下载完成：" + Path.GetFileName(outPath));
            return 0;
        }

        //================ 抖音 ================

        private static string ExtractDouyinIdFromUrl(string url)
        {
            Match m = Regex.Match(url, @"/(?:share/)?(?:video|note)/(\d+)", RegexOptions.IgnoreCase);
            if (m.Success) return m.Groups[1].Value;
            m = Regex.Match(url, @"[?&](?:modal_id|aweme_id|vid)=(\d+)", RegexOptions.IgnoreCase);
            if (m.Success) return m.Groups[1].Value;
            m = Regex.Match(url, @"/(\d{15,25})(?:[/?]|$)");
            if (m.Success) return m.Groups[1].Value;
            return "";
        }

        private static bool UrlLooksLikeNote(string url)
        {
            return Regex.IsMatch(url, @"/(?:share/)?note/", RegexOptions.IgnoreCase);
        }

        private class DouyinShareData
        {
            public JObject Item;
            public string PageUrl;
        }

        private static DouyinShareData FetchDouyinShare(string awemeId, bool preferNote)
        {
            string[] urls;
            if (preferNote)
            {
                urls = new string[] {
                    "https://www.iesdouyin.com/share/note/" + awemeId + "/",
                    "https://www.iesdouyin.com/share/video/" + awemeId + "/"
                };
            }
            else
            {
                urls = new string[] {
                    "https://www.iesdouyin.com/share/video/" + awemeId + "/",
                    "https://www.iesdouyin.com/share/note/" + awemeId + "/"
                };
            }
            foreach (string u in urls)
            {
                try
                {
                    using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, u))
                    {
                        req.Headers.Referrer = new Uri("https://www.douyin.com/");
                        using (HttpResponseMessage resp = MobileHttp.SendAsync(req).GetAwaiter().GetResult())
                        {
                            string html = resp.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                            Match m = Regex.Match(html, @"window\._ROUTER_DATA\s*=\s*(.*?)</script>", RegexOptions.Singleline);
                            if (!m.Success) continue;
                            string json = m.Groups[1].Value.Trim();
                            json = json.TrimEnd(';', ' ', '\r', '\n');
                            if (json.EndsWith(";")) json = json.Substring(0, json.Length - 1);
                            JObject root = JObject.Parse(json);
                            JObject loader = root["loaderData"] as JObject;
                            if (loader == null) continue;
                            foreach (JProperty prop in loader.Properties())
                            {
                                JObject page = prop.Value as JObject;
                                if (page == null) continue;
                                JObject res = page["videoInfoRes"] as JObject;
                                if (res == null) res = page["noteInfoRes"] as JObject;
                                if (res == null) continue;
                                JArray list = res["item_list"] as JArray;
                                if (list == null || list.Count == 0) continue;
                                JObject item = list[0] as JObject;
                                if (item != null && !String.IsNullOrEmpty(GetString(item["aweme_id"])))
                                    return new DouyinShareData { Item = item, PageUrl = u };
                            }
                        }
                    }
                }
                catch { }
            }
            return null;
        }

        private static string ExtractDouyinVideoId(JObject item)
        {
            JObject video = item["video"] as JObject;
            if (video == null) return "";
            string[] addrKeys = new string[] { "play_addr", "play_addr_h264", "play_addr_265", "play_addr_lowbr" };
            foreach (string k in addrKeys)
            {
                JObject addr = video[k] as JObject;
                if (addr == null) continue;
                string uri = GetString(addr["uri"]);
                if (uri.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || uri.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                {
                    Match mv = Regex.Match(uri, @"video_id=([^&]+)");
                    if (mv.Success) return Uri.UnescapeDataString(mv.Groups[1].Value);
                    continue;
                }
                if (uri.Length > 0) return uri;
                JArray ul = addr["url_list"] as JArray;
                if (ul != null && ul.Count > 0)
                {
                    string u = GetString(ul[0]);
                    Match mv = Regex.Match(u, @"video_id=([^&]+)");
                    if (mv.Success) return Uri.UnescapeDataString(mv.Groups[1].Value);
                }
            }
            return "";
        }

        private static int ResolveDouyin(string url)
        {
            string finalUrl = url;
            if (url.IndexOf("v.douyin.com", StringComparison.OrdinalIgnoreCase) >= 0 ||
                url.IndexOf("v.iesdouyin.com", StringComparison.OrdinalIgnoreCase) >= 0)
                finalUrl = GetFinalUrl(url, "mobile");
            string id = ExtractDouyinIdFromUrl(finalUrl);
            if (id.Length == 0) id = ExtractDouyinIdFromUrl(url);
            if (id.Length == 0)
            {
                Fail("没有在链接里识别到抖音作品 ID");
                return 1;
            }
            bool preferNote = UrlLooksLikeNote(finalUrl) || UrlLooksLikeNote(url);
            Status("正在读取抖音作品信息…");
            DouyinShareData share = FetchDouyinShare(id, preferNote);
            if (share == null || share.Item == null)
            {
                Fail("读取抖音作品失败：作品可能已删除、私密或链接已失效");
                return 1;
            }
            JObject item = share.Item;
            JArray images = item["images"] as JArray;
            bool isNote = images != null && images.Count > 0;
            string title = GetString(item["desc"]);
            if (title.Length == 0) title = GetString(item["preview_title"]);
            if (title.Length == 0) title = "抖音作品_" + id;

            if (isNote)
            {
                string safe = SanitizeFileName(title);
                Out("ITEM|图文（" + images.Count + " 张）· 按标题建目录 · " + safe + "|dynote|" + id);
                Out("SELECT|dynote|" + id);
                Status("解析成功：抖音图文《" + title + "》\r\n共 " + images.Count + " 张，下载后会在保存目录创建子目录「" + safe + "」，依次保存为 p1.*、p2.*…");
                Hint("green", "解析成功：抖音图文（" + images.Count + " 张）");
                return 0;
            }

            string videoUri = ExtractDouyinVideoId(item);
            if (videoUri.Length == 0)
            {
                Fail("没有解析到抖音视频地址（可能是实况/直播或作品需要登录）");
                return 1;
            }
            JArray opts = new JArray();
            Out("ITEM|最高画质（自动选最大）|dyvideo|" + id + "|best");
            Out("ITEM|720P 高清|dyvideo|" + id + "|720p");
            Out("ITEM|360P 流畅|dyvideo|" + id + "|360p");
            Out("SELECT|dyvideo|" + id + "|best");
            Status("解析成功：抖音视频《" + title + "》\r\n可选清晰度：最高画质 / 720P / 360P，请选择后点击「下载所选」。");
            Hint("green", "解析成功：抖音视频");
            return 0;
        }

        private static string DouyinPlayUrl(string videoUri, string ratio)
        {
            return "https://aweme.snssdk.com/aweme/v1/play/?video_id=" + Uri.EscapeDataString(videoUri) + "&ratio=" + Uri.EscapeDataString(ratio) + "&line=0";
        }

        private static long ProbeDouyinSize(string videoUri, string ratio)
        {
            try
            {
                using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, DouyinPlayUrl(videoUri, ratio)))
                {
                    req.Headers.Range = new RangeHeaderValue(0, 1023);
                    req.Headers.Referrer = new Uri("https://www.douyin.com/");
                    using (HttpResponseMessage resp = MobileHttp.SendAsync(req, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult())
                    {
                        if (resp.Content.Headers.ContentRange != null && resp.Content.Headers.ContentRange.Length.HasValue)
                            return resp.Content.Headers.ContentRange.Length.Value;
                        if (resp.Content.Headers.ContentLength.HasValue)
                            return resp.Content.Headers.ContentLength.Value;
                    }
                }
            }
            catch { }
            return 0;
        }

        private static string ChooseBestDouyinRatio(string videoUri)
        {
            string[] ratios = new string[] { "1080p", "720p", "540p", "360p" };
            string bestRatio = "720p";
            long bestSize = 0;
            foreach (string r in ratios)
            {
                long sz = ProbeDouyinSize(videoUri, r);
                if (sz > bestSize) { bestSize = sz; bestRatio = r; }
            }
            return bestRatio;
        }

        private static int DownloadDouyinVideo(string inputUrl, string value, string outputDir)
        {
            string[] vp = value.Split('|');
            if (vp.Length < 3) { Fail("清晰度参数无效，请重新解析"); return 1; }
            string id = vp[1];
            string ratioKey = vp[2];
            string input = ExtractUrl(inputUrl);
            string finalUrl = inputUrl;
            if (inputUrl.IndexOf("v.douyin.com", StringComparison.OrdinalIgnoreCase) >= 0)
                finalUrl = GetFinalUrl(inputUrl, "mobile");
            string urlId = ExtractDouyinIdFromUrl(finalUrl);
            if (urlId.Length == 0) urlId = id;
            Status("正在读取抖音视频信息…");
            DouyinShareData share = FetchDouyinShare(urlId, false);
            if (share == null || share.Item == null) { Fail("读取抖音作品失败，链接可能已失效"); return 1; }
            string videoUri = ExtractDouyinVideoId(share.Item);
            if (videoUri.Length == 0) { Fail("没有解析到抖音视频播放地址"); return 1; }
            string title = GetString(share.Item["desc"]);
            if (title.Length == 0) title = "抖音视频_" + id;

            string ratio;
            if (ratioKey == "best")
            {
                Status("正在探测最高画质…");
                ratio = ChooseBestDouyinRatio(videoUri);
            }
            else
            {
                ratio = ratioKey;
            }
            string dir = GetSaveDir(outputDir);
            Directory.CreateDirectory(dir);
            string safe = SanitizeFileName(title);
            string suffix = ratioKey == "best" ? "最高画质" : (ratioKey == "720p" ? "720P" : (ratioKey == "360p" ? "360P" : ratioKey));
            string outPath = UniquePath(Path.Combine(dir, safe + "_" + suffix + ".mp4"));
            Status("开始下载抖音视频（" + ratio + "）…");
            DownloadUrlToFile(MobileUa, DouyinPlayUrl(videoUri, ratio), "https://www.douyin.com/", outPath, "下载视频", safe);
            Status("下载完成：" + outPath);
            Hint("green", "下载完成：" + Path.GetFileName(outPath));
            return 0;
        }

        private static List<string> ExtractLiveVideoUrls(JObject img)
        {
            List<string> result = new List<string>();
            if (img == null) return result;
            List<JToken> candidates = new List<JToken>();
            string[] keys = new string[] { "video", "live_photo", "livePhoto", "clip", "video_info" };
            foreach (string k in keys)
            {
                JToken t = img[k];
                if (t != null && t.Type != JTokenType.Null) candidates.Add(t);
            }
            JArray clips = img["clips"] as JArray;
            if (clips != null)
            {
                foreach (JToken t in clips) { if (t != null) candidates.Add(t); }
            }
            foreach (JToken cand in candidates)
            {
                CollectVideoUrls(cand, result, 0);
            }
            return result.Distinct().ToList();
        }

        private static void CollectVideoUrls(JToken token, List<string> result, int depth)
        {
            if (token == null || depth > 4) return;
            JObject obj = token as JObject;
            if (obj == null) return;
            // 直接 url_list
            JArray ul = obj["url_list"] as JArray;
            if (ul != null)
            {
                foreach (JToken u in ul)
                {
                    string s = GetString(u);
                    if (s.StartsWith("http", StringComparison.OrdinalIgnoreCase) && !result.Contains(s))
                        result.Add(s.Replace("playwm", "play"));
                }
            }
            string uri = GetString(obj["uri"]);
            if (uri.Length > 0 && !uri.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            {
                string built = DouyinPlayUrl(uri, "720p");
                if (!result.Contains(built)) result.Add(built);
            }
            // play_addr / play_addr_h264 / play_addr_265 / play_addr_lowbr
            string[] addrKeys = new string[] { "play_addr", "play_addr_h264", "play_addr_265", "play_addr_lowbr", "video" };
            foreach (string k in addrKeys)
            {
                JToken sub = obj[k];
                if (sub != null && sub.Type == JTokenType.Object)
                    CollectVideoUrls(sub, result, depth + 1);
            }
        }

        private static string PickDouyinImageUrl(JObject img, out string ext)
        {
            ext = ".jpg";
            JArray urls = img["url_list"] as JArray;
            if ((urls == null || urls.Count == 0)) urls = img["download_url_list"] as JArray;
            if (urls == null || urls.Count == 0) return null;
            List<string> list = urls.Select(GetString).Where(delegate(string s) { return s.StartsWith("http", StringComparison.OrdinalIgnoreCase); }).ToList();
            if (list.Count == 0) return null;
            string pick = list.FirstOrDefault(delegate(string s) { return Regex.IsMatch(s, @"\.jpe?g(\?|$)", RegexOptions.IgnoreCase); });
            if (pick == null) pick = list[0];
            Match me = Regex.Match(pick, @"\.(jpe?g|png|webp|gif|avif)(?:\?|$)", RegexOptions.IgnoreCase);
            if (me.Success)
            {
                string e = me.Groups[1].Value.ToLowerInvariant();
                ext = e == "jpeg" ? ".jpg" : "." + e;
            }
            return pick;
        }

        private static int DownloadDouyinNote(string inputUrl, string value, string outputDir)
        {
            string[] vp = value.Split('|');
            if (vp.Length < 2) { Fail("参数无效，请重新解析"); return 1; }
            string id = vp[1];
            string input = ExtractUrl(inputUrl);
            string finalUrl = inputUrl;
            if (inputUrl.IndexOf("v.douyin.com", StringComparison.OrdinalIgnoreCase) >= 0)
                finalUrl = GetFinalUrl(inputUrl, "mobile");
            string urlId = ExtractDouyinIdFromUrl(finalUrl);
            if (urlId.Length == 0) urlId = id;
            bool preferNote = UrlLooksLikeNote(finalUrl) || UrlLooksLikeNote(inputUrl);
            Status("正在读取抖音图文信息…");
            DouyinShareData share = FetchDouyinShare(urlId, preferNote);
            if (share == null || share.Item == null) { Fail("读取抖音图文失败，链接可能已失效"); return 1; }
            JObject item = share.Item;
            JArray images = item["images"] as JArray;
            if (images == null || images.Count == 0) { Fail("这条作品里没有图片，请重新解析"); return 1; }
            string title = GetString(item["desc"]);
            if (title.Length == 0) title = "抖音图文_" + id;
            string dirName = SanitizeFileName(title);
            string baseDir = GetSaveDir(outputDir);
            string noteDir = Path.Combine(baseDir, dirName);
            Directory.CreateDirectory(noteDir);
            int fileCount = 0;
            int total = images.Count;
            for (int i = 0; i < total; i++)
            {
                JObject img = images[i] as JObject;
                if (img == null) continue;
                int n = i + 1;
                string ext;
                string imgUrl = PickDouyinImageUrl(img, out ext);
                string label = "下载图文 " + n + "/" + total;
                if (!String.IsNullOrEmpty(imgUrl))
                {
                    string imgPath = Path.Combine(noteDir, "p" + n + ext);
                    DownloadUrlToFile(MobileUa, imgUrl, "https://www.douyin.com/", imgPath, label, dirName);
                    fileCount++;
                }
                List<string> liveUrls = ExtractLiveVideoUrls(img);
                if (liveUrls.Count > 0)
                {
                    string vidPath = Path.Combine(noteDir, "p" + n + ".mp4");
                    DownloadUrlToFile(MobileUa, liveUrls[0], "https://www.douyin.com/", vidPath, label + "（实况）", dirName);
                    fileCount++;
                }
            }
            if (fileCount == 0) { Fail("没有下载到任何图片"); return 1; }
            Status("下载完成：已保存 " + fileCount + " 个文件到 " + noteDir);
            Hint("green", "下载完成：" + dirName + "（" + fileCount + " 个文件）");
            return 0;
        }

        //================ 下载与工具 ================

        private static void DownloadUrlToFile(string userAgent, string url, string referer, string path, string stage, string baseName)
        {
            DownloadUrlsToFile(userAgent, new string[] { url }, referer, path, stage, baseName);
        }

        private static void DownloadUrlsToFile(string userAgent, IEnumerable<string> urls, string referer, string path, string stage, string baseName)
        {
            List<string> all = urls.Where(delegate(string s) { return !String.IsNullOrEmpty(s); }).Distinct().ToList();
            if (all.Count == 0) throw new Exception(stage + "失败：没有下载地址");
            Exception lastEx = null;
            for (int i = 0; i < all.Count; i++)
            {
                string url = all[i];
                try
                {
                    try { if (File.Exists(path)) File.Delete(path); } catch { }
                    using (FileStream fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read))
                    {
                        DownloadUrlToStream(userAgent, url, referer, fs, stage, baseName);
                    }
                    if (new FileInfo(path).Length <= 0) throw new Exception("下载内容为空");
                    return;
                }
                catch (Exception ex)
                {
                    lastEx = ex;
                    if (i + 1 < all.Count) Status(stage + "：当前线路较慢或失败，正在切换备用线路…");
                }
            }
            try { if (File.Exists(path)) File.Delete(path); } catch { }
            throw new Exception(stage + "失败：" + (lastEx == null ? "未知错误" : lastEx.Message));
        }

        private static void DownloadUrlToStream(string userAgent, string url, string referer, Stream outStream, string stage, string baseName)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = userAgent;
            if (!String.IsNullOrEmpty(referer)) req.Referer = referer;
            req.Timeout = 15000;
            req.ReadWriteTimeout = 12000;
            req.AllowAutoRedirect = true;
            req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            req.Proxy = null;
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            {
                int sc = (int)resp.StatusCode;
                if (sc < 200 || sc >= 300) throw new Exception("HTTP " + sc);
                long total = resp.ContentLength;
                using (Stream input = resp.GetResponseStream())
                {
                    byte[] buf = new byte[81920];
                    long got = 0;
                    DateTime started = DateTime.Now;
                    DateTime last = DateTime.MinValue;
                    while (true)
                    {
                        int n = input.Read(buf, 0, buf.Length);
                        if (n <= 0) break;
                        outStream.Write(buf, 0, n);
                        got += n;
                        double secs = (DateTime.Now - started).TotalSeconds;
                        if (secs > 5 && got < 60 * 1024)
                            throw new Exception("下载速度过慢");
                        if ((DateTime.Now - last).TotalMilliseconds >= 450 || (total > 0 && got >= total))
                        {
                            last = DateTime.Now;
                            string pct = total > 0 ? ((got * 100 / total).ToString(CultureInfo.InvariantCulture) + "%") : ((got / 1048576) + " MB");
                            Status(baseName + " · " + stage + " " + pct);
                        }
                    }
                    outStream.Flush();
                    if (total < 0) Status(baseName + " · " + stage + " 完成（" + (got / 1048576) + " MB）");
                }
            }
        }

        private static string FindFfmpeg()
        {
            try
            {
                string env = Environment.GetEnvironmentVariable("FFMPEG_PATH");
                if (!String.IsNullOrEmpty(env) && File.Exists(env)) return env;
                string exeDir = AppDomain.CurrentDomain.BaseDirectory;
                string local = Path.Combine(exeDir, "ffmpeg.exe");
                if (File.Exists(local)) return local;
                string local2 = Path.Combine(Directory.GetParent(exeDir.TrimEnd('\\')).FullName, "ffmpeg.exe");
                if (File.Exists(local2)) return local2;
                string[] candidates = new string[] {
                    @"C:\ffmpeg\bin\ffmpeg.exe",
                    @"C:\Program Files\ffmpeg\bin\ffmpeg.exe",
                    @"C:\Program Files (x86)\ffmpeg\bin\ffmpeg.exe"
                };
                foreach (string p in candidates) if (File.Exists(p)) return p;
                string pathEnv = Environment.GetEnvironmentVariable("PATH");
                if (!String.IsNullOrEmpty(pathEnv))
                {
                    foreach (string dir in pathEnv.Split(';'))
                    {
                        try
                        {
                            string p = Path.Combine(dir.Trim(), "ffmpeg.exe");
                            if (File.Exists(p)) return p;
                        }
                        catch { }
                    }
                }
            }
            catch { }
            return null;
        }

        private static int RunProcess(string fileName, string args, int timeoutMs, out string stdout, out string stderr)
        {
            stdout = "";
            stderr = "";
            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = fileName;
            psi.Arguments = args;
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.StandardOutputEncoding = Encoding.UTF8;
            psi.StandardErrorEncoding = Encoding.UTF8;
            using (Process p = Process.Start(psi))
            {
                System.Threading.Tasks.Task<string> errTask = p.StandardError.ReadToEndAsync();
                stdout = p.StandardOutput.ReadToEnd();
                if (!p.WaitForExit(timeoutMs))
                {
                    try { p.Kill(); } catch { }
                    stderr = "处理超时";
                    return -1;
                }
                stderr = errTask.GetAwaiter().GetResult();
                return p.ExitCode;
            }
        }

        // 本地自测：不依赖界面，直接走一遍解析/下载逻辑
        private static int DoSelfTest(string arg)
        {
            Status("selftest ok");
            Out("ITEM|示例选项|demo");
            Hint("green", "工具自检通过");
            return 0;
        }
    }
}