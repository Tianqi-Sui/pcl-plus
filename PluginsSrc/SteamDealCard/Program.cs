using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace PclSteamDealCard
{
    internal class SearchRow
    {
        public int AppId;
        public string Name = "";
        public int Discount;
        public int FinalCents;
        public int InitialCents;
        public int Percent;
        public string Summary = "";
        public int ChineseReviews;
        public List<int> TagIds = new List<int>();
    }

    internal class SearchItem
    {
        public int AppId;
        public string Name = "";
    }

    internal class AppInfo
    {
        public int AppId;
        public string Name = "";
        public string Type = "";
        public string Description = "";
        public string Developers = "";
        public string Publishers = "";
        public string ReleaseDate = "";
        public bool ComingSoon;
        public int Metacritic;
        public int ReviewTotal;
        public int ReviewPercent;
        public string ReviewSummary = "";
        public int Discount;
        public int InitialCents;
        public int FinalCents;
        public bool IsFree;
        public bool HasPrice;
        public string HeaderImage = "";
        public string CapsuleImage = "";
        public List<string> Genres = new List<string>();
        public List<string> Screenshots = new List<string>();
        public List<string> FlavorTags = new List<string>();
        public string HeroFile = "";
        public string CapFile = "";
        public string HeroUri = "";
        public string CapUri = "";
    }

    internal class FilterSpec
    {
        public string PriceKey = "0-15";
        public string PriceLabel = "¥0–15";
        public int MinCents = 0;
        public int MaxCents = 1500;
        public bool MinExclusive = false;
        public bool MaxEnabled = true;
        public string SortKey = "hot";
        public string SortLabel = "热度最高 / 评价最好";
        public List<KeyValuePair<int, string>> Types = new List<KeyValuePair<int, string>>();
        public List<KeyValuePair<int, string>> Tags = new List<KeyValuePair<int, string>>();
        public List<KeyValuePair<int, string>> AllIds = new List<KeyValuePair<int, string>>();
        public List<string> SelectedNames = new List<string>();
    }

    internal static class Program
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        private static readonly HttpClient Http = CreateHttp();

        private static readonly string AppDataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PCL+SteamCard");
        private static readonly string CacheDir = Path.Combine(AppDataDir, "cache");
        private static readonly string WorkDir = Path.Combine(AppDataDir, "work");
        private static readonly string EdgeProfileDir = Path.Combine(AppDataDir, "edge_profile");

        private static readonly string[] TypeNames = new string[] {
            "动作", "冒险", "休闲", "独立", "大型多人在线", "竞速",
            "角色扮演", "模拟", "体育", "策略", "抢先体验", "免费开玩"
        };
        private static readonly int[] TypeTagIds = new int[] {
            19, 21, 597, 492, 128, 699,
            122, 599, 701, 9, 493, 113
        };
        private static readonly string[] TypeControlNames = new string[] {
            "TypeAction", "TypeAdventure", "TypeCasual", "TypeIndie", "TypeMMO", "TypeRacing",
            "TypeRPG", "TypeSimulation", "TypeSports", "TypeStrategy", "TypeEarlyAccess", "TypeFreeToPlay"
        };

        // 与 Custom.xaml 中的 48 个标签复选框顺序一致
        private static readonly string[] TagControlNames = new string[] {
            "Tag3859", "Tag1685", "Tag3843", "Tag3841", "Tag1775", "Tag6730", "Tag128", "Tag4182",
            "Tag1695", "Tag1662", "Tag1643", "Tag3810", "Tag7332", "Tag3834", "Tag1664", "Tag1667",
            "Tag1721", "Tag3978", "Tag1716", "Tag3959", "Tag42804", "Tag29482", "Tag1687", "Tag1645",
            "Tag4325", "Tag1676", "Tag12472", "Tag10235", "Tag4106", "Tag1663", "Tag3814", "Tag1774",
            "Tag4158", "Tag1743", "Tag1625", "Tag699", "Tag1621", "Tag1752", "Tag701", "Tag1755",
            "Tag3942", "Tag1684", "Tag3835", "Tag1666", "Tag4562", "Tag3964", "Tag3871", "Tag4166"
        };
        private static readonly Dictionary<int, string> TagNameMap = BuildTagNameMap();

        private static Dictionary<int, string> BuildTagNameMap()
        {
            Dictionary<int, string> d = new Dictionary<int, string>();
            d[3859] = "多人"; d[1685] = "合作"; d[3843] = "在线合作"; d[3841] = "本地合作";
            d[1775] = "玩家对战"; d[6730] = "玩家对战环境"; d[128] = "大型多人在线"; d[4182] = "单人";
            d[1695] = "开放世界"; d[1662] = "生存"; d[1643] = "建造"; d[3810] = "沙盒";
            d[7332] = "基地建设"; d[3834] = "探索"; d[1664] = "解谜"; d[1667] = "恐怖";
            d[1721] = "心理恐怖"; d[3978] = "生存恐怖"; d[1716] = "类 Rogue"; d[3959] = "轻度 Rogue";
            d[42804] = "动作类 Rogue"; d[29482] = "类魂系列"; d[1687] = "潜行"; d[1645] = "塔防";
            d[4325] = "回合制战斗"; d[1676] = "即时战略"; d[12472] = "管理"; d[10235] = "生活模拟";
            d[4106] = "动作冒险"; d[1663] = "第一人称射击"; d[3814] = "第三人称射击"; d[1774] = "射击";
            d[4158] = "清版动作"; d[1743] = "格斗"; d[1625] = "平台游戏"; d[699] = "竞速";
            d[1621] = "音乐"; d[1752] = "节奏"; d[701] = "体育"; d[1755] = "太空";
            d[3942] = "科幻"; d[1684] = "奇幻"; d[3835] = "后末日"; d[1666] = "卡牌游戏";
            d[4562] = "卡通"; d[3964] = "像素图形"; d[3871] = "2D"; d[4166] = "氛围";
            return d;
        }

        private static int Main(string[] args)
        {
            try { Console.OutputEncoding = new UTF8Encoding(false); } catch { }
            try
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | SecurityProtocolType.Tls11 | SecurityProtocolType.Tls;
                ServicePointManager.Expect100Continue = false;
            }
            catch { }
            try
            {
                if (args.Length == 0) { Out("STATUS|参数不足"); return 2; }
                string mode = args[0].ToLowerInvariant();
                Dictionary<string, string> kv = ParseArgs(args, 1);
                if (mode == "search") return DoSearch(kv);
                if (mode == "generate") return DoGenerate(kv);
                if (mode == "opendir") return DoOpenDir(kv);
                if (mode == "clear")
                {
                    Out("STATUS|已清除搜索框与指定游戏，可按下方筛选条件生成折扣榜单。");
                    Out("SET|GameQuery|");
                    Out("HINT|green|已清除指定游戏");
                    return 0;
                }
                Out("STATUS|未知命令：" + mode);
                return 2;
            }
            catch (Exception ex)
            {
                Out("LOG|" + OneLine(ex.ToString()));
                Fail(ex.Message);
                return 1;
            }
        }

        private static Dictionary<string, string> ParseArgs(string[] args, int start)
        {
            Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = start; i < args.Length; i++)
            {
                string s = args[i] ?? "";
                int idx = s.IndexOf('=');
                if (idx > 0) d[s.Substring(0, idx).Trim()] = s.Substring(idx + 1);
                else if (s.Length > 0) d[s] = "true";
            }
            return d;
        }

        private static string Val(Dictionary<string, string> a, string key)
        {
            string v;
            if (a.TryGetValue(key, out v)) return (v ?? "").Trim();
            return "";
        }

        private static bool IsChecked(Dictionary<string, string> a, string key)
        {
            string v = Val(a, key).ToLowerInvariant();
            return v == "true" || v == "1" || v == "yes";
        }

        private static void Out(string s) { Console.WriteLine(s); }
        private static string OneLine(string s) { return (s ?? "").Replace("\r", " ").Replace("\n", " ").Replace("|", "｜").Trim(); }
        private static void Status(string s) { Out("STATUS|" + OneLine(s)); }
        private static void Hint(string color, string s) { Out("HINT|" + color + "|" + OneLine(s)); }
        private static void Fail(string msg, string prefix = "生成失败：")
        {
            string m = OneLine(msg);
            Status(prefix + m);
            Hint("red", m);
        }

        private static HttpClient CreateHttp()
        {
            HttpClientHandler handler = new HttpClientHandler();
            handler.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            handler.UseCookies = false;
            HttpClient c = new HttpClient(handler);
            c.Timeout = TimeSpan.FromSeconds(35);
            c.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/126.0.0.0 Safari/537.36");
            c.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Language", "zh-CN,zh;q=0.9,en;q=0.6");
            c.DefaultRequestHeaders.TryAddWithoutValidation("Cookie", "birthtime=0; lastagecheckage=1-0-1990; wants_mature_content=1; Steam_Language=schinese");
            return c;
        }

        private static string GetString(string url, int maxRetries = 3)
        {
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, url))
                    {
                        req.Headers.TryAddWithoutValidation("Accept", "application/json,text/html,*/*");
                        using (HttpResponseMessage resp = Http.SendAsync(req).GetAwaiter().GetResult())
                        {
                            int code = (int)resp.StatusCode;
                            if (code == 429 && attempt < maxRetries)
                            {
                                Thread.Sleep(1800 * (attempt + 1));
                                continue;
                            }
                            if (!resp.IsSuccessStatusCode && attempt < maxRetries)
                            {
                                Thread.Sleep(700 * (attempt + 1));
                                continue;
                            }
                            resp.EnsureSuccessStatusCode();
                            return resp.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                        }
                    }
                }
                catch (Exception)
                {
                    if (attempt >= maxRetries) throw;
                    Thread.Sleep(700 * (attempt + 1));
                }
            }
        }

        // ================= 模糊搜索 =================

        private static string NormName(string s)
        {
            if (s == null) return "";
            StringBuilder sb = new StringBuilder();
            foreach (char ch in s.ToLowerInvariant())
            {
                if (char.IsLetterOrDigit(ch)) sb.Append(ch);
            }
            return sb.ToString();
        }

        private static int Levenshtein(string a, string b)
        {
            if (a.Length == 0) return b.Length;
            if (b.Length == 0) return a.Length;
            int[] prev = new int[b.Length + 1];
            int[] cur = new int[b.Length + 1];
            for (int j = 0; j <= b.Length; j++) prev[j] = j;
            for (int i = 1; i <= a.Length; i++)
            {
                cur[0] = i;
                for (int j = 1; j <= b.Length; j++)
                {
                    int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                    int del = prev[j] + 1;
                    int ins = cur[j - 1] + 1;
                    int sub = prev[j - 1] + cost;
                    cur[j] = Math.Min(Math.Min(del, ins), sub);
                }
                int[] tmp = prev; prev = cur; cur = tmp;
            }
            return prev[b.Length];
        }

        private static double ScoreGameName(string query, string name, int index)
        {
            string nq = NormName(query);
            string nn = NormName(name);
            if (nq.Length == 0 || nn.Length == 0) return 0;
            if (nn == nq) return 1200;
            double sc = 0;
            if (nn.IndexOf(nq, StringComparison.Ordinal) >= 0) sc += 430 + 90.0 * nq.Length / Math.Max(1, nn.Length);
            if (nq.IndexOf(nn, StringComparison.Ordinal) >= 0) sc += 310 + 90.0 * nn.Length / Math.Max(1, nq.Length);
            int dist = Levenshtein(nq, nn);
            double sim = 1.0 - (double)dist / Math.Max(nq.Length, nn.Length);
            sc += sim * 330;
            int cp = 0;
            while (cp < Math.Min(nq.Length, nn.Length) && nq[cp] == nn[cp]) cp++;
            sc += cp * 12;
            sc += Math.Max(0, 28 - index * 3);
            return sc;
        }

        private static int TryExtractAppId(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return 0;
            string t = raw.Trim();
            Match m = Regex.Match(t, @"/app/(\d+)");
            if (m.Success) { int id; if (int.TryParse(m.Groups[1].Value, out id)) return id; }
            m = Regex.Match(t, @"^\s*(\d{2,9})\s*$");
            if (m.Success) { int id; if (int.TryParse(m.Groups[1].Value, out id)) return id; }
            return 0;
        }

        private static List<SearchItem> FuzzySearch(string query)
        {
            List<SearchItem> result = new List<SearchItem>();
            HashSet<int> seen = new HashSet<int>();
            int directId = TryExtractAppId(query);
            if (directId > 0)
            {
                string nm = "AppID " + directId;
                try
                {
                    JObject data = GetAppDetailsData(directId);
                    if (data != null && data["name"] != null) nm = data["name"].ToString();
                }
                catch { }
                result.Add(new SearchItem { AppId = directId, Name = nm });
                seen.Add(directId);
            }

            string url = "https://store.steampowered.com/api/storesearch/?term=" + Uri.EscapeDataString(query) + "&cc=cn&l=schinese";
            string body = GetString(url);
            JObject root = JToken.Parse(body) as JObject;
            List<SearchItem> scored = new List<SearchItem>();
            Dictionary<int, double> scoreMap = new Dictionary<int, double>();
            if (root != null && root["items"] is JArray)
            {
                JArray items = (JArray)root["items"];
                for (int i = 0; i < items.Count; i++)
                {
                    JObject it = items[i] as JObject;
                    if (it == null) continue;
                    string tp = it["type"] != null ? it["type"].ToString() : "";
                    if (tp != "app") continue;
                    int id = 0;
                    int.TryParse(it["id"] != null ? it["id"].ToString() : "0", out id);
                    string name = it["name"] != null ? it["name"].ToString() : "";
                    if (id <= 0 || string.IsNullOrEmpty(name) || seen.Contains(id)) continue;
                    double sc = ScoreGameName(query, name, i);
                    scored.Add(new SearchItem { AppId = id, Name = name });
                    scoreMap[id] = sc;
                }
            }
            List<SearchItem> ordered = scored.OrderByDescending(delegate(SearchItem x)
            {
                double v;
                return scoreMap.TryGetValue(x.AppId, out v) ? v : 0;
            }).ToList();
            for (int i = 0; i < ordered.Count && result.Count < 12; i++)
            {
                if (seen.Contains(ordered[i].AppId)) continue;
                result.Add(ordered[i]);
                seen.Add(ordered[i].AppId);
            }
            return result;
        }

        private static int DoSearch(Dictionary<string, string> a)
        {
            string query = Val(a, "GameQuery");
            if (query == "")
            {
                Status("请先输入游戏名 / 关键词 / AppID / Steam 链接。");
                Hint("red", "请先输入要搜索的游戏");
                return 2;
            }
            Status("正在模糊搜索：" + query + " …");
            List<SearchItem> items = FuzzySearch(query);
            if (items.Count == 0)
            {
                Status("没有找到与“" + query + "”匹配的游戏，换个关键词或直接输入 AppID 试试。");
                Hint("red", "没有找到匹配的游戏");
                return 2;
            }
            for (int i = 0; i < items.Count; i++)
            {
                string label = OneLine(items[i].Name) + " · AppID " + items[i].AppId;
                Out("ITEM|" + label + "|" + items[i].AppId);
            }
            Out("SELECT|" + items[0].AppId);
            Status("找到 " + items.Count + " 个匹配结果，已默认选中“" + items[0].Name + "”。可在下拉框切换后点击「生成折扣速报图片」。");
            Hint("green", "模糊搜索完成：找到 " + items.Count + " 个结果");
            return 0;
        }

        // ================= Steam 数据 =================

        private static string AppDetailsCachePath(int appId)
        {
            return Path.Combine(CacheDir, "app_" + appId + ".json");
        }

        private static JObject GetAppDetailsData(int appId)
        {
            try { Directory.CreateDirectory(CacheDir); } catch { }
            string cp = AppDetailsCachePath(appId);
            try
            {
                if (File.Exists(cp) && (DateTime.UtcNow - File.GetLastWriteTimeUtc(cp)).TotalMinutes < 12)
                {
                    JObject cached = JToken.Parse(File.ReadAllText(cp, Encoding.UTF8)) as JObject;
                    if (cached != null) return cached;
                }
            }
            catch { }

            string url = "https://store.steampowered.com/api/appdetails?appids=" + appId + "&cc=cn&l=schinese";
            string body = GetString(url);
            JObject root = JToken.Parse(body) as JObject;
            if (root == null) return null;
            JObject wrap = root[appId.ToString(Inv)] as JObject;
            if (wrap == null) return null;
            bool ok = wrap["success"] != null && wrap["success"].ToString().ToLowerInvariant() == "true";
            if (!ok) return null;
            JObject data = wrap["data"] as JObject;
            if (data == null) return null;
            try { File.WriteAllText(cp, data.ToString(), Encoding.UTF8); } catch { }
            return data;
        }

        private static string FixImageUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return "";
            if (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) return "https://" + url.Substring(7);
            return url;
        }

        private static string JoinStrings(JToken arr, string sep)
        {
            if (arr == null || !(arr is JArray)) return "";
            List<string> list = new List<string>();
            foreach (JToken t in (JArray)arr)
            {
                string s = t != null ? t.ToString().Trim() : "";
                if (s != "") list.Add(s);
            }
            return string.Join(sep, list.ToArray());
        }

        private static int ToInt(JToken t, int def)
        {
            if (t == null || t.Type == JTokenType.Null) return def;
            int v;
            if (int.TryParse(t.ToString(), NumberStyles.Any, Inv, out v)) return v;
            return def;
        }

        private static bool HasChinese(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c >= 0x4E00 && c <= 0x9FFF) return true;
            }
            return false;
        }

        private static string NormalizeReleaseDate(string s)
        {
            s = (s ?? "").Trim();
            if (s == "") return "";
            Match m = Regex.Match(s, "^(\\d{4})\\s*年\\s*(\\d{1,2})\\s*月\\s*(\\d{1,2})\\s*日$");
            if (m.Success)
            {
                int y, mo, d;
                if (int.TryParse(m.Groups[1].Value, out y) && int.TryParse(m.Groups[2].Value, out mo) && int.TryParse(m.Groups[3].Value, out d))
                    return y.ToString("0000", Inv) + "-" + mo.ToString("00", Inv) + "-" + d.ToString("00", Inv);
            }
            return s;
        }

        private static string MakeSummary(string html)
        {
            if (string.IsNullOrEmpty(html)) return "";
            string s = html;
            s = Regex.Replace(s, "(?is)<(script|style)[^>]*>[\\s\\S]*?</\\1>", " ");
            s = Regex.Replace(s, "(?i)<br\\s*/?>", " ");
            s = Regex.Replace(s, "(?i)</p\\s*>", " ");
            s = Regex.Replace(s, "(?s)<[^>]+>", " ");
            s = WebUtility.HtmlDecode(s);
            s = s.Replace('\u00A0', ' ');
            s = Regex.Replace(s, "\\s+", " ").Trim();
            int limit = 88;
            if (s.Length <= limit) return s;
            int cut = -1;
            for (int i = 0; i < Math.Min(s.Length, limit); i++)
            {
                char c = s[i];
                if (c == '。' || c == '！' || c == '？' || c == '；') cut = i;
            }
            if (cut >= 30) return s.Substring(0, cut + 1).Trim();
            return s.Substring(0, limit).TrimEnd('，', '。', '、', '；', ' ') + "…";
        }

        private static AppInfo BuildAppInfo(int appId, SearchRow row, bool fetchStorePage)
        {
            JObject data = GetAppDetailsData(appId);
            if (data == null) return null;
            AppInfo info = new AppInfo();
            info.AppId = appId;
            info.Name = data["name"] != null ? data["name"].ToString() : (row != null ? row.Name : ("AppID " + appId));
            info.Type = data["type"] != null ? data["type"].ToString() : "";
            string shortDesc = data["short_description"] != null ? data["short_description"].ToString() : "";
            string aboutDesc = data["about_the_game"] != null ? data["about_the_game"].ToString() : "";
            // Steam 国区 appdetails 的 short_description 偶尔仍是英文，about_the_game 已本地化时优先用它
            if (HasChinese(shortDesc) && shortDesc.Trim().Length >= 8)
                info.Description = MakeSummary(shortDesc);
            else if (!string.IsNullOrWhiteSpace(aboutDesc))
                info.Description = MakeSummary(aboutDesc);
            else
                info.Description = MakeSummary(shortDesc);
            info.Developers = JoinStrings(data["developers"], " / ");
            info.Publishers = JoinStrings(data["publishers"], " / ");
            JObject rd = data["release_date"] as JObject;
            if (rd != null)
            {
                info.ReleaseDate = rd["date"] != null ? rd["date"].ToString() : "";
                info.ComingSoon = rd["coming_soon"] != null && rd["coming_soon"].ToString().ToLowerInvariant() == "true";
            }
            info.ReleaseDate = NormalizeReleaseDate(info.ReleaseDate);
            JObject mc = data["metacritic"] as JObject;
            if (mc != null) info.Metacritic = ToInt(mc["score"], 0);
            JObject rec = data["recommendations"] as JObject;
            if (rec != null) info.ReviewTotal = ToInt(rec["total"], 0);
            info.IsFree = data["is_free"] != null && data["is_free"].ToString().ToLowerInvariant() == "true";
            JObject po = data["price_overview"] as JObject;
            if (po != null)
            {
                info.HasPrice = true;
                info.Discount = ToInt(po["discount_percent"], 0);
                info.InitialCents = ToInt(po["initial"], 0);
                info.FinalCents = ToInt(po["final"], 0);
            }
            else if (row != null)
            {
                info.Discount = row.Discount;
                info.InitialCents = row.InitialCents;
                info.FinalCents = row.FinalCents;
                info.HasPrice = row.FinalCents > 0 || row.Discount > 0;
            }
            info.HeaderImage = FixImageUrl(data["header_image"] != null ? data["header_image"].ToString() : "");
            info.CapsuleImage = FixImageUrl(data["capsule_image"] != null ? data["capsule_image"].ToString() : "");
            JArray genres = data["genres"] as JArray;
            if (genres != null)
            {
                foreach (JToken g in genres)
                {
                    JObject go = g as JObject;
                    if (go != null && go["description"] != null) info.Genres.Add(go["description"].ToString());
                }
            }
            JArray shots = data["screenshots"] as JArray;
            if (shots != null)
            {
                for (int i = 0; i < shots.Count && i < 2; i++)
                {
                    JObject so = shots[i] as JObject;
                    if (so != null && so["path_full"] != null) info.Screenshots.Add(FixImageUrl(so["path_full"].ToString()));
                }
            }
            if (row != null)
            {
                info.ReviewPercent = row.Percent;
                info.ReviewSummary = row.Summary;
                if (info.ReviewTotal <= 0) info.ReviewTotal = row.ChineseReviews;
                foreach (int tid in row.TagIds)
                {
                    string tn;
                    if (TagNameMap.TryGetValue(tid, out tn) && !info.FlavorTags.Contains(tn)) info.FlavorTags.Add(tn);
                }
            }
            if (fetchStorePage || info.ReviewPercent <= 0)
            {
                FetchStoreReview(info);
            }
            if (string.IsNullOrEmpty(info.ReviewSummary)) info.ReviewSummary = RatingWord(info.ReviewPercent);
            return info;
        }

        private static string RatingWord(int percent)
        {
            if (percent <= 0) return "暂无评测";
            if (percent >= 95) return "好评如潮";
            if (percent >= 80) return "特别好评";
            if (percent >= 70) return "多半好评";
            if (percent >= 40) return "褒贬不一";
            return "多半差评";
        }

        private static void FetchStoreReview(AppInfo info)
        {
            try
            {
                string html = GetString("https://store.steampowered.com/app/" + info.AppId + "/?cc=cn&l=schinese");
                string decoded = WebUtility.HtmlDecode(html);
                Match ms = Regex.Match(decoded, "id=\"game_review_summary\"[^>]*>([^<]+)<");
                if (!ms.Success) ms = Regex.Match(decoded, "class=\"game_review_summary[^\"]*\"[^>]*>([^<]+)<");
                if (ms.Success)
                {
                    string sum = ms.Groups[1].Value.Trim();
                    if (sum != "") info.ReviewSummary = sum;
                }
                Match mp = Regex.Match(decoded, "(\\d+)%\\s*of the\\s+[\\d,]+\\s+user reviews");
                if (!mp.Success) mp = Regex.Match(decoded, "(\\d+)%\\s*篇用户评测");
                if (!mp.Success) mp = Regex.Match(decoded, "中有\\s*(\\d+)%\\s*为好评");
                if (!mp.Success) mp = Regex.Match(decoded, "(\\d+)%\\s*的用户评测为好评");
                if (mp.Success)
                {
                    int p;
                    if (int.TryParse(mp.Groups[1].Value, out p)) info.ReviewPercent = p;
                }
            }
            catch { }
        }

        private static List<SearchRow> ParseSearchRows(string resultsHtml)
        {
            List<SearchRow> rows = new List<SearchRow>();
            MatchCollection links = Regex.Matches(resultsHtml, "<a\\b[^>]*data-ds-appid=\"(\\d+)\"[\\s\\S]*?</a>");
            foreach (Match m in links)
            {
                string block = m.Value;
                int appId;
                if (!int.TryParse(m.Groups[1].Value, out appId) || appId <= 0) continue;
                Match mt = Regex.Match(block, "<span class=\"title\">([^<]+)</span>");
                if (!mt.Success) continue;
                SearchRow r = new SearchRow();
                r.AppId = appId;
                r.Name = WebUtility.HtmlDecode(mt.Groups[1].Value).Trim();
                Match md = Regex.Match(block, "data-discount=\"(\\d+)\"");
                if (md.Success) int.TryParse(md.Groups[1].Value, out r.Discount);
                Match mp = Regex.Match(block, "data-price-final=\"(\\d+)\"");
                if (mp.Success) int.TryParse(mp.Groups[1].Value, out r.FinalCents);
                Match mo = Regex.Match(block, "discount_original_price[^>]*>[^0-9]*(?:¥|￥)?\\s*([0-9,]+(?:\\.[0-9]+)?)");
                if (mo.Success)
                {
                    decimal d0;
                    if (decimal.TryParse(mo.Groups[1].Value.Replace(",", ""), NumberStyles.Any, Inv, out d0))
                        r.InitialCents = (int)Math.Round(d0 * 100m);
                }
                if (r.InitialCents <= 0 && r.Discount > 0 && r.Discount < 100)
                    r.InitialCents = (int)Math.Round(r.FinalCents / (1.0 - r.Discount / 100.0));
                Match mtip = Regex.Match(block, "data-tooltip-html=\"([^\"]*)\"");
                if (mtip.Success)
                {
                    string tip = WebUtility.HtmlDecode(mtip.Groups[1].Value);
                    string[] parts = Regex.Split(tip, "<br\\s*/?>", RegexOptions.IgnoreCase);
                    r.Summary = parts.Length > 0 ? parts[0].Trim() : "";
                    Match mperc = Regex.Match(tip, "(\\d+)%");
                    if (mperc.Success) int.TryParse(mperc.Groups[1].Value, out r.Percent);
                    Match mcnt = Regex.Match(tip, "([\\d,]+)\\s*篇");
                    if (mcnt.Success) int.TryParse(mcnt.Groups[1].Value.Replace(",", ""), out r.ChineseReviews);
                }
                Match mtag = Regex.Match(block, "data-ds-tagids=\"\\[([^\\]]*)\\]\"");
                if (mtag.Success)
                {
                    foreach (string ts in mtag.Groups[1].Value.Split(','))
                    {
                        int tid;
                        if (int.TryParse(ts.Trim(), out tid)) r.TagIds.Add(tid);
                    }
                }
                rows.Add(r);
            }
            return rows;
        }

        private static bool PriceMatches(FilterSpec spec, int cents)
        {
            if (spec.MinCents > 0 && cents < spec.MinCents) return false;
            if (spec.MinCents > 0 && spec.MinExclusive && cents <= spec.MinCents) return false;
            if (spec.MaxEnabled && cents > spec.MaxCents) return false;
            return true;
        }

        private static string BuildSearchUrl(FilterSpec spec, bool topSellers, int start)
        {
            StringBuilder url = new StringBuilder();
            url.Append("https://store.steampowered.com/search/?specials=1&category1=998");
            if (topSellers) url.Append("&filter=topsellers");
            else url.Append("&sort_by=Reviews_DESC");
            if (spec.AllIds.Count > 0)
            {
                url.Append("&tags=").Append(string.Join(",", spec.AllIds.Select(delegate(KeyValuePair<int, string> x) { return x.Key.ToString(Inv); }).ToArray()));
            }
            if (spec.MaxEnabled && spec.MaxCents > 0)
            {
                int maxYuan = (int)Math.Ceiling(spec.MaxCents / 100.0);
                if (maxYuan > 0 && maxYuan <= 100000) url.Append("&maxprice=").Append(maxYuan.ToString(Inv));
            }
            url.Append("&start=").Append(start.ToString(Inv));
            url.Append("&count=100&cc=cn&l=schinese");
            return url.ToString();
        }

        private static int MergeSearchPage(List<SearchRow> all, HashSet<int> seen, FilterSpec spec, string url)
        {
            int pageCount = 0;
            try
            {
                string html = GetString(url);
                List<SearchRow> pageRows = ParseSearchRows(html);
                pageCount = pageRows.Count;
                foreach (SearchRow r in pageRows)
                {
                    if (r.Discount <= 0) continue;
                    if (!PriceMatches(spec, r.FinalCents)) continue;
                    if (seen.Contains(r.AppId)) continue;
                    seen.Add(r.AppId);
                    all.Add(r);
                }
            }
            catch { }
            return pageCount;
        }

        private static List<SearchRow> FetchSearchRows(FilterSpec spec, int wantCount, out int totalCount)
        {
            // Steam 的“用户评测”排序近期改为口碑加权，纯评测数榜不再稳定；
            // 改用 热销折扣榜单(2页) + 高评价折扣榜单(1~2页) 合并候选后本地排序。
            List<SearchRow> all = new List<SearchRow>();
            HashSet<int> seen = new HashSet<int>();
            for (int start = 0; start <= 100; start += 100)
            {
                int got = MergeSearchPage(all, seen, spec, BuildSearchUrl(spec, true, start));
                if (got < 60) break;
                Thread.Sleep(120);
            }
            int ratedPages = spec.SortKey == "rating" ? 2 : 1;
            for (int i = 0; i < ratedPages; i++)
            {
                int got = MergeSearchPage(all, seen, spec, BuildSearchUrl(spec, false, i * 100));
                if (got == 0) break;
                Thread.Sleep(120);
            }
            totalCount = all.Count;
            return all;
        }

        private static List<SearchRow> SortRowsPreliminary(List<SearchRow> rows, string sortKey)
        {
            if (sortKey == "rating")
                return rows.OrderByDescending(delegate(SearchRow r) { return r.Percent; }).ThenByDescending(delegate(SearchRow r) { return r.ChineseReviews; }).ToList();
            if (sortKey == "discount")
                return rows.OrderByDescending(delegate(SearchRow r) { return r.Discount; }).ThenByDescending(delegate(SearchRow r) { return r.ChineseReviews; }).ToList();
            if (sortKey == "price_asc")
                return rows.OrderBy(delegate(SearchRow r) { return r.FinalCents; }).ThenByDescending(delegate(SearchRow r) { return r.ChineseReviews; }).ToList();
            return rows.OrderByDescending(delegate(SearchRow r) { return r.ChineseReviews; }).ThenByDescending(delegate(SearchRow r) { return r.Percent; }).ToList();
        }

        private static List<AppInfo> SortInfos(List<AppInfo> infos, string sortKey)
        {
            if (sortKey == "rating")
                return infos.OrderByDescending(delegate(AppInfo x) { return x.ReviewPercent; }).ThenByDescending(delegate(AppInfo x) { return x.ReviewTotal; }).ToList();
            if (sortKey == "discount")
                return infos.OrderByDescending(delegate(AppInfo x) { return x.Discount; }).ThenByDescending(delegate(AppInfo x) { return x.ReviewTotal; }).ToList();
            if (sortKey == "price_asc")
                return infos.OrderBy(delegate(AppInfo x) { return x.FinalCents; }).ThenByDescending(delegate(AppInfo x) { return x.ReviewTotal; }).ToList();
            return infos.OrderByDescending(delegate(AppInfo x) { return x.ReviewTotal; }).ThenByDescending(delegate(AppInfo x) { return x.ReviewPercent; }).ToList();
        }

        private static List<AppInfo> BuildInfos(List<SearchRow> rows, int maxCount)
        {
            List<SearchRow> take = rows.Take(maxCount).ToList();
            AppInfo[] arr = new AppInfo[take.Count];
            ParallelOptions po = new ParallelOptions();
            po.MaxDegreeOfParallelism = 5;
            Parallel.For(0, take.Count, po, delegate(int i)
            {
                try
                {
                    SearchRow row = take[i];
                    AppInfo info = BuildAppInfo(row.AppId, row, false);
                    if (info != null && info.Type == "game") arr[i] = info;
                }
                catch (Exception ex)
                {
                    Out("LOG|appdetails " + take[i].AppId + ": " + OneLine(ex.Message));
                }
                Thread.Sleep(60);
            });
            List<AppInfo> list = new List<AppInfo>();
            for (int i = 0; i < arr.Length; i++) if (arr[i] != null) list.Add(arr[i]);
            return list;
        }

        private static List<AppInfo> FetchSideDeals(FilterSpec priceSpec, HashSet<int> exclude, int need)
        {
            FilterSpec noTag = new FilterSpec();
            noTag.PriceKey = priceSpec.PriceKey;
            noTag.PriceLabel = priceSpec.PriceLabel;
            noTag.MinCents = priceSpec.MinCents;
            noTag.MaxCents = priceSpec.MaxCents;
            noTag.MinExclusive = priceSpec.MinExclusive;
            noTag.MaxEnabled = priceSpec.MaxEnabled;
            List<AppInfo> picked = new List<AppInfo>();
            int dummy;
            List<SearchRow> rows;
            try { rows = FetchSearchRows(noTag, 60, out dummy); }
            catch { rows = new List<SearchRow>(); }
            List<SearchRow> sorted = SortRowsPreliminary(rows.Where(delegate(SearchRow r) { return !exclude.Contains(r.AppId); }).ToList(), "hot");
            List<AppInfo> infos = SortInfos(BuildInfos(sorted, Math.Max(16, need + 6)), "hot");
            foreach (AppInfo ai in infos)
            {
                if (exclude.Contains(ai.AppId)) continue;
                picked.Add(ai);
                exclude.Add(ai.AppId);
                if (picked.Count >= need) break;
            }
            if (picked.Count < need)
            {
                // 放下价格限制，用全站热门折扣补齐画面
                FilterSpec any = new FilterSpec();
                any.MinCents = 0; any.MaxCents = 0; any.MaxEnabled = false; any.PriceKey = "any"; any.PriceLabel = "不限价格";
                try
                {
                    List<SearchRow> more = FetchSearchRows(any, 60, out dummy);
                    List<SearchRow> msorted = SortRowsPreliminary(more.Where(delegate(SearchRow r) { return !exclude.Contains(r.AppId); }).ToList(), "hot");
                    List<AppInfo> minfos = SortInfos(BuildInfos(msorted, Math.Max(14, need + 6)), "hot");
                    foreach (AppInfo ai in minfos)
                    {
                        if (exclude.Contains(ai.AppId)) continue;
                        picked.Add(ai);
                        exclude.Add(ai.AppId);
                        if (picked.Count >= need) break;
                    }
                }
                catch { }
            }
            return picked;
        }

        // ================= 图片缓存 =================

        private static byte[] DownloadImageBytes(string url)
        {
            try
            {
                using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, url))
                {
                    req.Headers.TryAddWithoutValidation("Referer", "https://store.steampowered.com/");
                    using (HttpResponseMessage resp = Http.SendAsync(req).GetAwaiter().GetResult())
                    {
                        if (!resp.IsSuccessStatusCode) return null;
                        string ct = resp.Content.Headers.ContentType != null ? resp.Content.Headers.ContentType.MediaType : "";
                        if (!string.IsNullOrEmpty(ct) && ct.IndexOf("image", StringComparison.OrdinalIgnoreCase) < 0) return null;
                        byte[] bytes = resp.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult();
                        if (bytes == null || bytes.Length < 600) return null;
                        return bytes;
                    }
                }
            }
            catch { return null; }
        }

        private static string EnsureCachedImage(string url, string fileName)
        {
            if (string.IsNullOrEmpty(url)) return "";
            try { Directory.CreateDirectory(CacheDir); } catch { }
            string local = Path.Combine(CacheDir, fileName);
            try
            {
                if (File.Exists(local) && new FileInfo(local).Length > 600) return local;
            }
            catch { }
            byte[] bytes = DownloadImageBytes(url);
            if (bytes == null) return "";
            try
            {
                File.WriteAllBytes(local, bytes);
                return local;
            }
            catch { return ""; }
        }

        private static string LocalToUri(string localPath)
        {
            if (string.IsNullOrEmpty(localPath)) return "";
            return new Uri(localPath).AbsoluteUri;
        }

        private static string PrepareImages(AppInfo info)
        {
            string heroKey = "hero_" + info.AppId + ".jpg";
            string capKey = "cap_" + info.AppId + ".jpg";
            List<string> heroCandidates = new List<string>();
            heroCandidates.Add("https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/" + info.AppId + "/library_hero.jpg");
            if (!string.IsNullOrEmpty(info.HeaderImage)) heroCandidates.Add(info.HeaderImage);
            foreach (string s in info.Screenshots) heroCandidates.Add(s);
            if (!string.IsNullOrEmpty(info.CapsuleImage)) heroCandidates.Add(info.CapsuleImage);

            string heroLocal = "";
            foreach (string u in heroCandidates)
            {
                heroLocal = EnsureCachedImage(u, heroKey);
                if (!string.IsNullOrEmpty(heroLocal)) break;
            }
            info.HeroFile = heroLocal;
            info.HeroUri = !string.IsNullOrEmpty(heroLocal) ? LocalToUri(heroLocal)
                : (heroCandidates.Count > 0 ? heroCandidates[0] : "");

            List<string> capCandidates = new List<string>();
            if (!string.IsNullOrEmpty(info.HeaderImage)) capCandidates.Add(info.HeaderImage);
            if (!string.IsNullOrEmpty(info.CapsuleImage)) capCandidates.Add(info.CapsuleImage);
            if (info.Screenshots.Count > 0) capCandidates.Add(info.Screenshots[0]);
            string capLocal = "";
            foreach (string u in capCandidates)
            {
                capLocal = EnsureCachedImage(u, capKey);
                if (!string.IsNullOrEmpty(capLocal)) break;
            }
            info.CapFile = capLocal;
            info.CapUri = !string.IsNullOrEmpty(capLocal) ? LocalToUri(capLocal)
                : (capCandidates.Count > 0 ? capCandidates[0] : info.HeroUri);
            return info.HeroUri;
        }

        private static void PrepareImagesParallel(List<AppInfo> list)
        {
            ParallelOptions po = new ParallelOptions();
            po.MaxDegreeOfParallelism = 5;
            Parallel.ForEach(list, po, delegate(AppInfo info)
            {
                try { PrepareImages(info); } catch { }
                Thread.Sleep(40);
            });
        }

        // ================= HTML 生成 =================

        private static string HE(string s) { return WebUtility.HtmlEncode(s ?? ""); }
        private static string Yuan(int cents) { return (cents / 100.0).ToString("0.00", Inv); }
        private static string YuanSym(int cents) { return "¥" + Yuan(cents); }
        private static string CountStr(int n) { return n.ToString("N0", Inv); }
        private static string Shorten(string s, int max)
        {
            s = s ?? "";
            if (s.Length <= max) return s;
            return s.Substring(0, Math.Max(1, max - 1)) + "…";
        }
        private static string SafeFileName(string s)
        {
            StringBuilder sb = new StringBuilder();
            foreach (char ch in (s ?? ""))
            {
                if ("<>:\"/\\|?*".IndexOf(ch) >= 0 || char.IsControl(ch)) continue;
                sb.Append(ch);
                if (sb.Length >= 22) break;
            }
            return sb.ToString().Trim();
        }

        private static string FlavorLabel(AppInfo info)
        {
            if (info.FlavorTags.Count > 0)
            {
                List<string> picked = new List<string>();
                foreach (string t in info.FlavorTags)
                {
                    if (picked.Count >= 2) break;
                    if (t == "独立" || t == "抢先体验" || t == "免费开玩") continue;
                    if (!picked.Contains(t)) picked.Add(t);
                }
                if (picked.Count > 0) return string.Join(" · ", picked.ToArray());
            }
            if (info.Genres.Count > 0) return string.Join(" · ", info.Genres.Take(2).ToArray());
            return "Steam 折扣精选";
        }

        private static string BuildStatsHtml(bool specific, List<AppInfo> picks, AppInfo hero)
        {
            StringBuilder sb = new StringBuilder();
            if (specific)
            {
                string priceVal; string priceCls = "green";
                if (hero.IsFree || (hero.HasPrice && hero.FinalCents == 0)) { priceVal = "免费"; priceCls = "green"; }
                else if (hero.HasPrice) { priceVal = YuanSym(hero.FinalCents); priceCls = "green"; }
                else if (hero.ComingSoon) { priceVal = "即将推出"; priceCls = "gold"; }
                else { priceVal = "暂无"; priceCls = "gold"; }
                string discVal = hero.Discount > 0 ? "-" + hero.Discount + "%" : "无折扣";
                string discCls = hero.Discount > 0 ? "orange" : "";
                string rateVal = hero.ReviewPercent > 0 ? hero.ReviewPercent + "<small>%</small>" : "暂无";
                string totalVal = hero.ReviewTotal > 0 ? CountStr(hero.ReviewTotal) + "<small>篇</small>" : "暂无";
                sb.Append("<div class=\"stat\"><span class=\"label\">当前价格</span><span class=\"val ").Append(priceCls).Append("\">").Append(HE(priceVal)).Append("</span></div>");
                sb.Append("<div class=\"stat\"><span class=\"label\">当前折扣</span><span class=\"val ").Append(discCls).Append("\">").Append(discVal).Append("</span></div>");
                sb.Append("<div class=\"stat\"><span class=\"label\">玩家好评</span><span class=\"val blue\">").Append(rateVal).Append("</span></div>");
                sb.Append("<div class=\"stat\"><span class=\"label\">评测总数</span><span class=\"val\">").Append(totalVal).Append("</span></div>");
                return sb.ToString();
            }
            int minCents = int.MaxValue;
            int maxDisc = 0;
            int minPct = 101;
            bool anyPrice = false;
            foreach (AppInfo x in picks)
            {
                if (x.HasPrice && !x.IsFree && x.FinalCents > 0)
                {
                    anyPrice = true;
                    if (x.FinalCents < minCents) minCents = x.FinalCents;
                }
                if (x.Discount > maxDisc) maxDisc = x.Discount;
                if (x.ReviewPercent > 0 && x.ReviewPercent < minPct) minPct = x.ReviewPercent;
            }
            string minStr = anyPrice ? YuanSym(minCents) : "免费";
            string pctStr = minPct <= 100 ? "≥" + minPct + "<small>%</small>" : "—";
            sb.Append("<div class=\"stat\"><span class=\"label\">本期收录</span><span class=\"val\">").Append(picks.Count).Append("<small>款特惠</small></span></div>");
            sb.Append("<div class=\"stat\"><span class=\"label\">最低到手</span><span class=\"val green\">").Append(HE(minStr)).Append("</span></div>");
            sb.Append("<div class=\"stat\"><span class=\"label\">最高折扣</span><span class=\"val orange\">-").Append(maxDisc).Append("<small>%</small></span></div>");
            sb.Append("<div class=\"stat\"><span class=\"label\">好评率门槛</span><span class=\"val blue\">").Append(pctStr).Append("</span></div>");
            return sb.ToString();
        }

        private static string BuildHeroHtml(AppInfo info, bool specific, FilterSpec spec)
        {
            StringBuilder sb = new StringBuilder();
            string imgUri = !string.IsNullOrEmpty(info.HeroUri) ? info.HeroUri : "";
            string genreText = info.Genres.Count > 0 ? string.Join(" / ", info.Genres.Take(2).ToArray()) : "Steam 游戏";
            string caption = "STEAM APP " + info.AppId + " · " + string.Join(" · ", info.Genres.Take(3).ToArray()).ToUpperInvariant();
            string focus = specific
                ? (info.Discount > 0 ? "◆ 指定游戏 · 当前折扣中" : (info.IsFree ? "◆ 指定游戏 · 免费开玩" : "◆ 指定游戏 · 当前未折扣"))
                : "◆ 本期焦点 · 热度与口碑之选";

            string offClass = "art-off";
            string offB = "-" + info.Discount + "%";
            string offSpan = "OFF";
            bool freeGame = info.IsFree || (info.HasPrice && info.FinalCents == 0 && info.Discount == 0);
            if (info.Discount > 0)
            {
                offB = "-" + info.Discount + "%";
            }
            else if (freeGame)
            {
                offClass = "art-off free";
                offB = "免费";
                offSpan = "FREE";
            }
            else
            {
                offClass = "art-off nopard";
                offB = "原价";
                offSpan = "NO DEAL";
            }

            sb.Append("<section class=\"hero\">");
            sb.Append("<div class=\"hero-art\">");
            if (!string.IsNullOrEmpty(imgUri)) sb.Append("<img class=\"art\" src=\"").Append(HE(imgUri)).Append("\" alt=\"\">");
            sb.Append("<div class=\"focus-tag\">").Append(HE(focus)).Append("</div>");
            sb.Append("<div class=\"").Append(offClass).Append("\"><b>").Append(HE(offB)).Append("</b><span>").Append(offSpan).Append("</span></div>");
            sb.Append("<div class=\"art-caption\">").Append(HE(caption)).Append("</div>");
            sb.Append("</div>");

            sb.Append("<div class=\"hero-body\">");
            sb.Append("<div class=\"hero-title-row\"><div class=\"hero-title\">").Append(HE(info.Name)).Append("</div>");
            sb.Append("<div class=\"hero-en\">").Append(HE(genreText + " · AppID " + info.AppId)).Append("</div></div>");
            string desc = !string.IsNullOrEmpty(info.Description) ? info.Description : "Steam 国区游戏资料与当前价格信息。";
            sb.Append("<div class=\"hero-desc\">").Append(HE(desc)).Append("</div>");

            // 标签行
            sb.Append("<div class=\"tag-row\">");
            if (specific)
            {
                sb.Append("<span class=\"tag blue\">指定游戏</span>");
                if (info.Discount > 0) sb.Append("<span class=\"tag orange\">折扣中</span>");
                else if (freeGame) sb.Append("<span class=\"tag green\">免费开玩</span>");
                else sb.Append("<span class=\"tag\">当前未折扣</span>");
                if (info.HasPrice && info.Discount > 0) sb.Append("<span class=\"tag green\">").Append(HE(YuanSym(info.FinalCents))).Append("</span>");
                if (info.Genres.Count > 0) sb.Append("<span class=\"tag\">").Append(HE(info.Genres[0])).Append("</span>");
                string rw = string.IsNullOrEmpty(info.ReviewSummary) ? "暂无评测" : info.ReviewSummary;
                if (info.ReviewPercent > 0) rw += " " + info.ReviewPercent + "%";
                sb.Append("<span class=\"tag gold\">").Append(HE(rw)).Append("</span>");
            }
            else
            {
                sb.Append("<span class=\"tag orange\">最近折扣</span>");
                if (spec.PriceLabel != "不限价格") sb.Append("<span class=\"tag green\">").Append(HE(spec.PriceLabel)).Append("</span>");
                if (spec.SelectedNames.Count > 0)
                {
                    for (int i = 0; i < spec.SelectedNames.Count && i < 2; i++)
                        sb.Append("<span class=\"tag ").Append(i == 0 ? "blue" : "orange").Append("\">").Append(HE(Shorten(spec.SelectedNames[i], 8))).Append("</span>");
                }
                else if (info.Genres.Count > 0)
                {
                    sb.Append("<span class=\"tag blue\">").Append(HE(info.Genres[0])).Append("</span>");
                }
                if (info.FlavorTags.Count > 0) sb.Append("<span class=\"tag\">").Append(HE(Shorten(info.FlavorTags[0], 8))).Append("</span>");
                string rw = info.ReviewPercent > 0 ? ((string.IsNullOrEmpty(info.ReviewSummary) ? RatingWord(info.ReviewPercent) : info.ReviewSummary) + " " + info.ReviewPercent + "%") : "暂无评测";
                sb.Append("<span class=\"tag gold\">").Append(HE(rw)).Append("</span>");
            }
            sb.Append("</div>");

            // 元数据
            string dev = string.IsNullOrEmpty(info.Developers) ? "—" : info.Developers;
            string pub = string.IsNullOrEmpty(info.Publishers) ? "—" : info.Publishers;
            string rel = string.IsNullOrEmpty(info.ReleaseDate) ? "—" : info.ReleaseDate;
            string meta = info.Metacritic > 0 ? info.Metacritic + " / 100" : "—";
            string rateText = info.ReviewPercent > 0 ? ((string.IsNullOrEmpty(info.ReviewSummary) ? RatingWord(info.ReviewPercent) : info.ReviewSummary) + " " + info.ReviewPercent + "%") : "暂无评测";
            string totalText = info.ReviewTotal > 0 ? CountStr(info.ReviewTotal) + " 篇" : "暂无评测";
            sb.Append("<div class=\"hero-meta\">");
            sb.Append("<div class=\"row\"><span class=\"k\">开发商</span><span class=\"v\">").Append(HE(dev)).Append("</span></div>");
            sb.Append("<div class=\"row\"><span class=\"k\">发行商</span><span class=\"v\">").Append(HE(pub)).Append("</span></div>");
            sb.Append("<div class=\"row\"><span class=\"k\">发售日期</span><span class=\"v\">").Append(HE(rel)).Append("</span></div>");
            sb.Append("<div class=\"row\"><span class=\"k\">Metacritic</span><span class=\"v gold\">").Append(HE(meta)).Append("</span></div>");
            sb.Append("<div class=\"row\"><span class=\"k\">玩家评测</span><span class=\"v green\">").Append(HE(rateText)).Append("</span></div>");
            sb.Append("<div class=\"row\"><span class=\"k\">评测总数</span><span class=\"v blue\">").Append(HE(totalText)).Append("</span></div>");
            sb.Append("</div>");

            // 价格行
            sb.Append("<div class=\"hero-price\">");
            if (info.Discount > 0 && info.HasPrice)
            {
                sb.Append("<div class=\"price-main\"><span class=\"cur\">¥</span><span class=\"now\">").Append(Yuan(info.FinalCents)).Append("</span></div>");
                sb.Append("<div class=\"price-side\"><span class=\"old\">原价 ").Append(HE(YuanSym(info.InitialCents))).Append("</span><span class=\"save\">立省 ").Append(HE(YuanSym(info.InitialCents - info.FinalCents))).Append(" · ").Append(DiscountFold(info.Discount)).Append("</span></div>");
            }
            else if (freeGame)
            {
                sb.Append("<div class=\"price-main freetext\"><span class=\"now\">免费开玩</span></div>");
                sb.Append("<div class=\"price-side\"><span class=\"note\">免费游玩 · 无需购买</span></div>");
            }
            else if (info.HasPrice)
            {
                sb.Append("<div class=\"price-main nodiscount\"><span class=\"cur\">¥</span><span class=\"now\">").Append(Yuan(info.FinalCents)).Append("</span></div>");
                sb.Append("<div class=\"price-side\"><span class=\"note\">Steam 国区当前价格</span><span class=\"note\">当前未开启折扣</span></div>");
            }
            else
            {
                string txt = info.ComingSoon ? "即将推出" : "暂无价格";
                sb.Append("<div class=\"price-main nodiscount freetext\"><span class=\"now\">").Append(txt).Append("</span></div>");
                sb.Append("<div class=\"price-side\"><span class=\"note\">Steam 商店暂未公布国区价格</span></div>");
            }
            string noteTxt = specific ? "指定游戏速报 · 国区实时价格" : "符合当前筛选 · 折扣与好评兼具";
            sb.Append("<div class=\"match-note\"><span class=\"check\">✓</span>").Append(HE(noteTxt)).Append("</div>");
            sb.Append("</div>");

            sb.Append("</div></section>");
            return sb.ToString();
        }

        private static string DiscountFold(int discount)
        {
            if (discount <= 0) return "无折扣";
            double fold = (100 - discount) / 10.0;
            if (Math.Abs(fold - Math.Round(fold)) < 0.05) return "仅 " + ((int)Math.Round(fold)).ToString(Inv) + " 折";
            return "仅 " + fold.ToString("0.#", Inv) + " 折";
        }

        private static string BuildCardHtml(AppInfo info)
        {
            string rate = info.ReviewPercent > 0
                ? ((string.IsNullOrEmpty(info.ReviewSummary) ? RatingWord(info.ReviewPercent) : info.ReviewSummary) + " " + info.ReviewPercent + "%")
                : "暂无评测";
            string genres = info.Genres.Count > 0 ? string.Join(" / ", info.Genres.Take(4).ToArray()) : "Steam 游戏";
            string img = !string.IsNullOrEmpty(info.CapUri) ? info.CapUri : info.HeroUri;
            StringBuilder sb = new StringBuilder();
            sb.Append("<article class=\"deal\">");
            sb.Append("<div class=\"deal-art\">");
            if (!string.IsNullOrEmpty(img)) sb.Append("<img src=\"").Append(HE(img)).Append("\" alt=\"\">");
            sb.Append("<span class=\"off\">-").Append(info.Discount).Append("%</span>");
            sb.Append("<span class=\"rank\">").Append(HE(FlavorLabel(info))).Append("</span>");
            sb.Append("</div>");
            sb.Append("<div class=\"deal-body\">");
            sb.Append("<div class=\"deal-title\">").Append(HE(info.Name)).Append("</div>");
            sb.Append("<div class=\"deal-meta\"><span class=\"rate\">").Append(HE(rate)).Append("</span><span class=\"sep\">·</span><span>").Append(HE(genres)).Append("</span></div>");
            sb.Append("<div class=\"deal-bottom\">");
            sb.Append("<div class=\"deal-price\"><span class=\"cur\">¥</span><span class=\"now\">").Append(Yuan(info.FinalCents)).Append("</span><span class=\"old\">").Append(HE(YuanSym(info.InitialCents))).Append("</span></div>");
            sb.Append("<div class=\"deal-save\">省 ").Append(HE(YuanSym(Math.Max(0, info.InitialCents - info.FinalCents)))).Append("</div>");
            sb.Append("</div></div></article>");
            return sb.ToString();
        }

        private static string BuildTickerHtml(AppInfo info)
        {
            return "<div class=\"tick\"><span class=\"name\">" + HE(info.Name) + "</span><span class=\"off\">-" + info.Discount + "%</span><span class=\"now\">" + HE(YuanSym(info.FinalCents)) + "</span><span class=\"old\">" + HE(YuanSym(info.InitialCents)) + "</span></div>";
        }

        private static string BuildChip(string cls, string text, bool withX)
        {
            return "<span class=\"fchip " + cls + "\">" + HE(text) + (withX ? " <b>×</b>" : "") + "</span>";
        }

        private static string BuildTemplateHtml(
            string titleSuffix, string subtitleHtml, string countPill, string datePill, string filterLabel,
            string chipsHtml, string matchHtml, string statsHtml, string heroHtml, string sideTitle, string sideSub,
            string cardsHtml, string tickersHtml, string footerFilter, string bgImage, string dateDot, string pageTitle)
        {
            string templatePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "template.html");
            string html;
            if (File.Exists(templatePath)) html = File.ReadAllText(templatePath, Encoding.UTF8);
            else throw new Exception("找不到模板文件 template.html");
            Dictionary<string, string> map = new Dictionary<string, string>();
            map["{{PAGE_TITLE}}"] = HE(pageTitle);
            map["{{TITLE_SUFFIX}}"] = HE(titleSuffix);
            map["{{SUBTITLE_HTML}}"] = subtitleHtml;
            map["{{COUNT_PILL}}"] = HE(countPill);
            map["{{DATE_PILL}}"] = HE(datePill);
            map["{{FILTER_LABEL}}"] = HE(filterLabel);
            map["{{CHIPS_HTML}}"] = chipsHtml;
            map["{{MATCH_HTML}}"] = matchHtml;
            map["{{STATS_HTML}}"] = statsHtml;
            map["{{HERO_HTML}}"] = heroHtml;
            map["{{SIDE_TITLE}}"] = HE(sideTitle);
            map["{{SIDE_SUB}}"] = HE(sideSub);
            map["{{CARDS_HTML}}"] = cardsHtml;
            map["{{TICKERS_HTML}}"] = tickersHtml;
            map["{{FOOTER_FILTER}}"] = HE(footerFilter);
            map["{{BG_IMAGE}}"] = HE(bgImage);
            map["{{DATE_DOT}}"] = HE(dateDot);
            foreach (KeyValuePair<string, string> kv in map) html = html.Replace(kv.Key, kv.Value ?? "");
            return html;
        }

        // ================= 排序筛选与生成 =================

        private static bool TryParseFilter(Dictionary<string, string> a, out FilterSpec spec, out string error)
        {
            error = "";
            spec = new FilterSpec();
            // 标签最多 8 个
            for (int i = 0; i < TagControlNames.Length; i++)
            {
                string ctl = TagControlNames[i];
                if (ctl.EndsWith("_ALT")) continue;
                int tid;
                if (!int.TryParse(ctl.Substring(3), out tid)) continue;
                string tname;
                if (!TagNameMap.TryGetValue(tid, out tname)) continue;
                if (IsChecked(a, ctl))
                {
                    spec.Tags.Add(new KeyValuePair<int, string>(tid, tname));
                    spec.AllIds.Add(new KeyValuePair<int, string>(tid, tname));
                    spec.SelectedNames.Add(tname);
                }
            }
            if (spec.Tags.Count > 8)
            {
                error = "最多只能选择 8 个标签（当前选了 " + spec.Tags.Count + " 个），请取消部分已选标签后再生成。";
                return false;
            }
            for (int i = 0; i < TypeControlNames.Length; i++)
            {
                if (IsChecked(a, TypeControlNames[i]))
                {
                    KeyValuePair<int, string> item = new KeyValuePair<int, string>(TypeTagIds[i], TypeNames[i]);
                    spec.Types.Add(item);
                    if (!spec.AllIds.Any(delegate(KeyValuePair<int, string> x) { return x.Key == item.Key; }))
                        spec.AllIds.Add(item);
                    if (!spec.SelectedNames.Contains(TypeNames[i])) spec.SelectedNames.Add(TypeNames[i]);
                }
            }
            // 价格
            string pk = Val(a, "PriceRange");
            if (pk == "") pk = "0-15";
            if (pk == "any") { spec.PriceKey = "any"; spec.PriceLabel = "不限价格"; spec.MinCents = 0; spec.MaxCents = 0; spec.MaxEnabled = false; }
            else if (pk == "0-15") { spec.PriceKey = pk; spec.PriceLabel = "¥0–15"; spec.MinCents = 0; spec.MaxCents = 1500; spec.MaxEnabled = true; }
            else if (pk == "15-30") { spec.PriceKey = pk; spec.PriceLabel = "¥15–30"; spec.MinCents = 1500; spec.MinExclusive = true; spec.MaxCents = 3000; spec.MaxEnabled = true; }
            else if (pk == "30-60") { spec.PriceKey = pk; spec.PriceLabel = "¥30–60"; spec.MinCents = 3000; spec.MinExclusive = true; spec.MaxCents = 6000; spec.MaxEnabled = true; }
            else if (pk == "60-100") { spec.PriceKey = pk; spec.PriceLabel = "¥60–100"; spec.MinCents = 6000; spec.MinExclusive = true; spec.MaxCents = 10000; spec.MaxEnabled = true; }
            else if (pk == "100-200") { spec.PriceKey = pk; spec.PriceLabel = "¥100–200"; spec.MinCents = 10000; spec.MinExclusive = true; spec.MaxCents = 20000; spec.MaxEnabled = true; }
            else if (pk == "200+") { spec.PriceKey = pk; spec.PriceLabel = "¥200 以上"; spec.MinCents = 20000; spec.MinExclusive = true; spec.MaxCents = 0; spec.MaxEnabled = false; }
            else if (pk == "custom")
            {
                decimal dmin, dmax;
                string smin = Val(a, "MinPrice");
                string smax = Val(a, "MaxPrice");
                if (smin != "" && !decimal.TryParse(smin, NumberStyles.Any, Inv, out dmin)) { error = "自定义最低价不是有效数字：" + smin; return false; }
                if (smax != "" && !decimal.TryParse(smax, NumberStyles.Any, Inv, out dmax)) { error = "自定义最高价不是有效数字：" + smax; return false; }
                int minC = 0, maxC = 0; bool hasMin = false, hasMax = false;
                if (smin != "")
                {
                    decimal.TryParse(smin, NumberStyles.Any, Inv, out dmin);
                    if (dmin < 0) { error = "最低价不能小于 0"; return false; }
                    minC = (int)Math.Round(dmin * 100m); hasMin = true;
                }
                if (smax != "")
                {
                    decimal.TryParse(smax, NumberStyles.Any, Inv, out dmax);
                    if (dmax < 0) { error = "最高价不能小于 0"; return false; }
                    maxC = (int)Math.Round(dmax * 100m); hasMax = true;
                }
                if (hasMin && hasMax && minC > maxC) { error = "自定义价格区间无效：最低价不能高于最高价"; return false; }
                spec.PriceKey = "custom";
                spec.MinCents = hasMin ? minC : 0;
                spec.MinExclusive = false;
                spec.MaxEnabled = hasMax;
                spec.MaxCents = maxC;
                spec.PriceLabel = (hasMin ? "¥" + Yuan(minC) : "¥0") + "–" + (hasMax ? "¥" + Yuan(maxC) : "不限");
            }
            else { spec.PriceKey = "0-15"; spec.PriceLabel = "¥0–15"; spec.MinCents = 0; spec.MaxCents = 1500; spec.MaxEnabled = true; }

            string sk = Val(a, "SortMode");
            if (sk == "") sk = "hot";
            spec.SortKey = sk;
            if (sk == "rating") spec.SortLabel = "评价最好";
            else if (sk == "discount") spec.SortLabel = "折扣力度";
            else if (sk == "price_asc") spec.SortLabel = "价格从低到高";
            else { spec.SortKey = "hot"; spec.SortLabel = "热度最高 / 评价最好"; }
            return true;
        }

        private static int DoGenerate(Dictionary<string, string> a)
        {
            Directory.CreateDirectory(AppDataDir);
            Directory.CreateDirectory(WorkDir);
            string selected = Val(a, "GameSelected");
            string query = Val(a, "GameQuery");
            if (selected != "" || query != "")
            {
                int appId = 0;
                if (selected != "" && int.TryParse(selected.Trim(), out appId) && appId > 0)
                {
                    return GenerateSpecific(appId, a);
                }
                int direct = TryExtractAppId(query);
                if (direct > 0) return GenerateSpecific(direct, a);
                if (query == "")
                {
                    Fail("请选择搜索结果，或输入要指定的游戏。");
                    return 2;
                }
                Status("正在模糊匹配指定游戏：" + query + " …");
                List<SearchItem> found = FuzzySearch(query);
                if (found.Count == 0)
                {
                    Fail("没有找到与“" + query + "”匹配的游戏，请换个关键词或输入 AppID。");
                    return 2;
                }
                return GenerateSpecific(found[0].AppId, a);
            }
            return GenerateFiltered(a);
        }

        private static int GenerateFiltered(Dictionary<string, string> a)
        {
            FilterSpec spec;
            string error;
            if (!TryParseFilter(a, out spec, out error))
            {
                Fail(error);
                return 2;
            }
            Status("正在从 Steam 获取折扣游戏并应用筛选…");
            int totalCount;
            List<SearchRow> rows;
            try { rows = FetchSearchRows(spec, 60, out totalCount); }
            catch (Exception ex) { Fail("Steam 数据获取失败：" + OneLine(ex.Message)); return 1; }
            if (rows.Count == 0)
            {
                Fail("没有找到符合当前筛选条件的折扣游戏，请减少标签 / 类型或放宽价格区间后再试。");
                return 2;
            }
            Status("正在整理游戏详情与评价数据…");
            List<SearchRow> pre = SortRowsPreliminary(rows, spec.SortKey);
            if (spec.SortKey == "hot")
            {
                List<SearchRow> high = pre.Where(delegate(SearchRow r) { return r.Percent <= 0 || r.Percent >= 85; }).ToList();
                if (high.Count >= 12) pre = high;
                else
                {
                    List<SearchRow> ok = pre.Where(delegate(SearchRow r) { return r.Percent <= 0 || r.Percent >= 75; }).ToList();
                    if (ok.Count >= 12) pre = ok;
                }
            }
            List<AppInfo> infos = SortInfos(BuildInfos(pre, 24), spec.SortKey);
            infos = infos.Where(delegate(AppInfo x)
            {
                if (x.HasPrice && !x.IsFree && !PriceMatches(spec, x.FinalCents)) return false;
                return true;
            }).ToList();
            if (infos.Count == 0)
            {
                Fail("筛选到的高评分游戏详情不足，请放宽筛选条件后重试。");
                return 2;
            }
            List<AppInfo> picks = infos.Take(9).ToList();
            int matchedCount = picks.Count;
            bool usedFallback = false;
            if (picks.Count < 9)
            {
                usedFallback = true;
                HashSet<int> exclude = new HashSet<int>(picks.Select(delegate(AppInfo x) { return x.AppId; }));
                List<AppInfo> more = FetchSideDeals(spec, exclude, 9 - picks.Count);
                picks.AddRange(more);
            }
            if (picks.Count < 5)
            {
                Fail("符合条件的折扣游戏过少，仅找到 " + pickedCount(picks) + " 款，请放宽筛选条件后重试。");
                return 2;
            }
            Status("正在下载封面并渲染 1280×720 图片…");
            PrepareImagesParallel(picks);
            AppInfo hero = picks[0];
            List<AppInfo> side = picks.Skip(1).Take(4).ToList();
            List<AppInfo> ticker = picks.Skip(5).Take(4).ToList();

            DateTime now = DateTime.Now;
            string month = now.ToString("MMM", CultureInfo.InvariantCulture).ToUpperInvariant();
            string weekday = "周" + "日一二三四五六"[ (int)now.DayOfWeek ];
            string datePill = now.ToString("yyyy.MM.dd", Inv) + " " + weekday;
            string dateDot = now.ToString("yyyy-MM-dd", Inv);
            string dateShort = month + " " + now.Day.ToString(Inv);

            string suffix;
            if (spec.SelectedNames.Count > 0)
            {
                List<string> names = spec.SelectedNames.Take(2).ToList();
                suffix = string.Join(" · ", names.ToArray()) + " 精选";
            }
            else if (spec.PriceLabel == "¥0–15")
            {
                suffix = "15 元以内精选";
            }
            else if (spec.PriceLabel != "不限价格")
            {
                suffix = spec.PriceLabel + " 精选";
            }
            else suffix = "当前特惠精选";

            string subtitle = HE(dateShort) + " · 最近折扣 · 价格 " + HE(spec.PriceLabel) + " · " + HE(spec.SortLabel) + " · <b>国区人民币 CNY</b>";
            string filterSummary = "筛选：最近折扣 / 价格 " + spec.PriceLabel + " / " + spec.SortLabel;
            if (spec.Types.Count > 0) filterSummary += " / 类型：" + string.Join("、", spec.Types.Select(delegate(KeyValuePair<int, string> x) { return x.Value; }).ToArray());
            if (spec.Tags.Count > 0) filterSummary += " / 标签(" + spec.Tags.Count + "/8)：" + string.Join("、", spec.Tags.Select(delegate(KeyValuePair<int, string> x) { return x.Value; }).ToArray());

            // 筛选栏 chips
            StringBuilder chips = new StringBuilder();
            chips.Append(BuildChip("orange", "最近折扣", true));
            if (spec.PriceLabel != "不限价格") chips.Append(BuildChip("green", spec.PriceLabel, true));
            if (spec.SelectedNames.Count == 0)
            {
                chips.Append(BuildChip("red", "热度最高", true));
                chips.Append(BuildChip("blue", "评价最好", true));
            }
            else
            {
                chips.Append(BuildChip("red", spec.SortLabel.Split(' ')[0], true));
                int shown = 0;
                foreach (string n in spec.SelectedNames)
                {
                    if (shown >= 3) break;
                    chips.Append(BuildChip(shown % 2 == 0 ? "blue" : "orange", Shorten(n, 8), true));
                    shown++;
                }
                if (spec.SelectedNames.Count > shown)
                    chips.Append(BuildChip("gold", "+" + (spec.SelectedNames.Count - shown) + " 个筛选", false));
            }

            string matchHtml = "已匹配 <span class=\"hit\">" + picks.Count + "</span> 款 · 排序：" + HE(spec.SortLabel);
            string countPill = picks.Count + " 款折扣精选在促";
            string footerFilter = "数据来源：Steam 商店公开接口 · 国区人民币 CNY · " + filterSummary + " · 请以 Steam 实时页面为准";
            string pageTitle = "Steam 折扣速报 · " + suffix;
            string cardsHtml = string.Join("\n", side.Select(BuildCardHtml).ToArray());
            string tickersHtml = string.Join("\n", ticker.Select(BuildTickerHtml).ToArray());
            string statsHtml = BuildStatsHtml(false, picks, hero);
            string heroHtml = BuildHeroHtml(hero, false, spec);
            string bg = !string.IsNullOrEmpty(hero.HeroUri) ? hero.HeroUri : "";
            string html = BuildTemplateHtml(suffix, subtitle, countPill, datePill, "标签筛选", chips.ToString(), matchHtml, statsHtml,
                heroHtml, usedFallback ? "更多低价好评" : "更多低价好评", "TOP RATED · 按热度与口碑精选",
                cardsHtml, tickersHtml, footerFilter, bg, dateDot, pageTitle);

            string outPath = Path.Combine(ResolveSaveDir(Val(a, "SaveDir")), "Steam折扣速报_" + now.ToString("yyyyMMdd_HHmmss", Inv) + ".png");
            return RenderAndReport(html, outPath, picks.Count + " 款精选");
        }

        private static int pickedCount(List<AppInfo> list) { return list == null ? 0 : list.Count; }

        private static int GenerateSpecific(int appId, Dictionary<string, string> a)
        {
            Status("正在获取指定游戏详情（AppID " + appId + "）…");
            AppInfo hero;
            try { hero = BuildAppInfo(appId, null, true); }
            catch (Exception ex) { Fail("获取游戏详情失败：" + OneLine(ex.Message)); return 1; }
            if (hero == null)
            {
                Fail("未找到 AppID " + appId + " 的 Steam 游戏信息。");
                return 2;
            }
            if (hero.Type != "game")
            {
                Fail("AppID " + appId + " 不是游戏（类型：" + hero.Type + "），请搜索游戏本体。");
                return 2;
            }
            Status("正在获取同期特惠推荐…");
            HashSet<int> exclude = new HashSet<int>();
            exclude.Add(hero.AppId);
            FilterSpec any = new FilterSpec();
            any.MinCents = 0; any.MaxCents = 0; any.MaxEnabled = false; any.PriceKey = "any"; any.PriceLabel = "不限价格";
            List<AppInfo> others = FetchSideDeals(any, exclude, 8);
            if (others.Count < 8) others = FetchSideDeals(any, exclude, 8 - others.Count);
            List<AppInfo> all = new List<AppInfo>();
            all.Add(hero);
            all.AddRange(others);
            Status("正在下载封面并渲染 1280×720 图片…");
            PrepareImagesParallel(all);
            List<AppInfo> side = others.Take(4).ToList();
            List<AppInfo> ticker = others.Skip(4).Take(4).ToList();

            DateTime now = DateTime.Now;
            string month = now.ToString("MMM", CultureInfo.InvariantCulture).ToUpperInvariant();
            string weekday = "周" + "日一二三四五六"[ (int)now.DayOfWeek ];
            string datePill = now.ToString("yyyy.MM.dd", Inv) + " " + weekday;
            string dateDot = now.ToString("yyyy-MM-dd", Inv);
            string dateShort = month + " " + now.Day.ToString(Inv);

            string subtitle = HE(dateShort) + " · 指定游戏 · 热度最高 / 评价最好 · <b>国区人民币 CNY</b>";
            StringBuilder chips = new StringBuilder();
            chips.Append(BuildChip("blue", "指定游戏", true));
            chips.Append(BuildChip("orange", Shorten(hero.Name, 12), true));
            if (hero.Discount > 0) chips.Append(BuildChip("red", "折扣中 -" + hero.Discount + "%", true));
            else if (hero.IsFree) chips.Append(BuildChip("green", "免费开玩", true));
            else chips.Append(BuildChip("gold", "当前未折扣", true));
            chips.Append(BuildChip("green", "AppID " + hero.AppId, false));

            string matchHtml = "已定位 AppID " + hero.AppId + " · 指定游戏速报";
            string countPill = "指定游戏速报";
            string filterSummary = "指定游戏：" + hero.Name + "（AppID " + hero.AppId + "）";
            string footerFilter = "数据来源：Steam 商店公开接口 · 国区人民币 CNY · 当前价格与折扣请以 Steam 实时页面为准";
            string pageTitle = "Steam 折扣速报 · " + hero.Name;
            string cardsHtml = string.Join("\n", side.Select(BuildCardHtml).ToArray());
            string tickersHtml = string.Join("\n", ticker.Select(BuildTickerHtml).ToArray());
            string statsHtml = BuildStatsHtml(true, all, hero);
            string heroHtml = BuildHeroHtml(hero, true, null);
            string bg = !string.IsNullOrEmpty(hero.HeroUri) ? hero.HeroUri : "";
            string html = BuildTemplateHtml("指定游戏速报", subtitle, countPill, datePill, "当前条件", chips.ToString(), matchHtml, statsHtml,
                heroHtml, "同期特惠推荐", "MORE DEALS · 国区折扣精选",
                cardsHtml, tickersHtml, footerFilter, bg, dateDot, pageTitle);
            string fname = "Steam折扣速报_" + (SafeFileName(hero.Name) == "" ? ("App" + appId) : SafeFileName(hero.Name)) + "_" + now.ToString("yyyyMMdd_HHmmss", Inv) + ".png";
            string outPath = Path.Combine(ResolveSaveDir(Val(a, "SaveDir")), fname);
            return RenderAndReport(html, outPath, hero.Name);
        }

        // ================= 渲染输出 =================

        private static string ResolveSaveDir(string raw)
        {
            string dir = (raw ?? "").Trim().Trim('"');
            if (dir == "")
                dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "PCL+Steam折扣速报");
            else
                dir = Environment.ExpandEnvironmentVariables(dir);
            try { Directory.CreateDirectory(dir); } catch { }
            return dir;
        }

        private static int DoOpenDir(Dictionary<string, string> a)
        {
            string dir = ResolveSaveDir(Val(a, "SaveDir"));
            try
            {
                Process.Start("explorer.exe", "\"" + dir.TrimEnd('\\') + "\"");
                Status("已打开保存目录：" + dir);
                Hint("green", "已打开保存目录");
                return 0;
            }
            catch (Exception ex)
            {
                Fail("打开目录失败：" + ex.Message);
                return 1;
            }
        }

        private static string FindBrowser()
        {
            List<string> cands = new List<string>();
            string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (!string.IsNullOrEmpty(pf86)) cands.Add(Path.Combine(pf86, "Microsoft", "Edge", "Application", "msedge.exe"));
            if (!string.IsNullOrEmpty(pf)) cands.Add(Path.Combine(pf, "Microsoft", "Edge", "Application", "msedge.exe"));
            if (!string.IsNullOrEmpty(pf86)) cands.Add(Path.Combine(pf86, "Google", "Chrome", "Application", "chrome.exe"));
            if (!string.IsNullOrEmpty(pf)) cands.Add(Path.Combine(pf, "Google", "Chrome", "Application", "chrome.exe"));
            if (!string.IsNullOrEmpty(local)) cands.Add(Path.Combine(local, "Google", "Chrome", "Application", "chrome.exe"));
            foreach (string c in cands) if (File.Exists(c)) return c;
            return "";
        }

        private static bool RenderWithBrowser(string browser, string htmlPath, string outPath, string profileDir)
        {
            string tempOut = Path.Combine(WorkDir, "shot_" + Guid.NewGuid().ToString("N") + ".png");
            try { if (File.Exists(tempOut)) File.Delete(tempOut); } catch { }
            string htmlUri = new Uri(htmlPath).AbsoluteUri;
            StringBuilder args = new StringBuilder();
            args.Append("--headless=new --disable-gpu --hide-scrollbars --no-first-run --no-default-browser-check --disable-extensions --disable-sync --disable-component-update --disable-default-apps --disable-background-networking --force-device-scale-factor=1 --window-size=1280,720");
            args.Append(" --user-data-dir=\"").Append(profileDir).Append("\"");
            args.Append(" --allow-file-access-from-files --run-all-compositor-stages-before-draw --virtual-time-budget=3200");
            args.Append(" --screenshot=\"").Append(tempOut).Append("\"");
            args.Append(" \"").Append(htmlUri).Append("\"");
            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = browser;
            psi.Arguments = args.ToString();
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardError = true;
            psi.RedirectStandardOutput = true;
            Process p = null;
            try
            {
                p = Process.Start(psi);
                if (p == null) return false;
                try
                {
                    // 持续排空输出流，避免浏览器因管道写满卡住；同时允许启动器进程提前退出后截图继续写入
                    p.OutputDataReceived += delegate { };
                    p.ErrorDataReceived += delegate { };
                    p.BeginOutputReadLine();
                    p.BeginErrorReadLine();
                }
                catch { }
                Stopwatch sw = Stopwatch.StartNew();
                DateTime exitedAt = DateTime.MinValue;
                long lastLen = -1;
                int stable = 0;
                bool ok = false;
                // Edge 的启动进程有时会先退出，真正的渲染进程 2~4 秒后才把截图写完；
                // 因此不能只看进程退出，而要轮询截图文件直到写完且大小稳定。
                while (sw.ElapsedMilliseconds < 25000)
                {
                    long len = 0;
                    try
                    {
                        if (File.Exists(tempOut)) len = new FileInfo(tempOut).Length;
                    }
                    catch { len = 0; }
                    if (len > 20000)
                    {
                        if (len == lastLen) stable++;
                        else { lastLen = len; stable = 0; }
                        if (stable >= 2) { ok = true; break; }
                    }
                    bool exited;
                    try { exited = p.HasExited; } catch { exited = true; }
                    if (exited)
                    {
                        if (exitedAt == DateTime.MinValue) exitedAt = DateTime.UtcNow;
                        else if ((DateTime.UtcNow - exitedAt).TotalMilliseconds > 8000) break;
                    }
                    Thread.Sleep(150);
                }
                if (!ok)
                {
                    KillProcessTree(p);
                    return false;
                }
                try { if (!p.HasExited) p.WaitForExit(1500); } catch { }
                // 复制到最终路径（重试几次，避免浏览器还没释放文件句柄）
                for (int i = 0; i < 12; i++)
                {
                    try
                    {
                        File.Copy(tempOut, outPath, true);
                        return true;
                    }
                    catch { Thread.Sleep(150); }
                }
                return false;
            }
            catch
            {
                KillProcessTree(p);
                return false;
            }
            finally
            {
                try { if (File.Exists(tempOut)) File.Delete(tempOut); } catch { }
            }
        }

        private static void KillProcessTree(Process p)
        {
            if (p == null) return;
            try
            {
                if (p.HasExited) return;
                ProcessStartInfo k = new ProcessStartInfo("taskkill.exe", "/PID " + p.Id.ToString(Inv) + " /T /F");
                k.UseShellExecute = false;
                k.CreateNoWindow = true;
                k.RedirectStandardOutput = true;
                k.RedirectStandardError = true;
                using (Process kp = Process.Start(k))
                {
                    if (kp != null)
                    {
                        try { kp.StandardOutput.ReadToEnd(); kp.StandardError.ReadToEnd(); } catch { }
                        try { kp.WaitForExit(3000); } catch { }
                    }
                }
            }
            catch
            {
                try { if (!p.HasExited) p.Kill(); } catch { }
            }
        }

        private static string MakeUniqueOutPath(string path)
        {
            if (!File.Exists(path)) return path;
            string dir = Path.GetDirectoryName(path) ?? "";
            string name = Path.GetFileNameWithoutExtension(path);
            string ext = Path.GetExtension(path);
            for (int i = 2; i < 1000; i++)
            {
                string p = Path.Combine(dir, name + "_" + i.ToString(Inv) + ext);
                if (!File.Exists(p)) return p;
            }
            return Path.Combine(dir, name + "_" + Guid.NewGuid().ToString("N").Substring(0, 6) + ext);
        }

        private static int RenderAndReport(string html, string outPath, string summaryName)
        {
            Directory.CreateDirectory(WorkDir);
            string htmlPath = Path.Combine(WorkDir, "card_" + Guid.NewGuid().ToString("N") + ".html");
            File.WriteAllText(htmlPath, html, new UTF8Encoding(false));
            outPath = MakeUniqueOutPath(outPath);
            string browser = FindBrowser();
            if (browser == "")
            {
                Fail("没有找到 Microsoft Edge 或 Google Chrome，无法渲染图片。请安装 Edge 后重试。");
                return 1;
            }
            bool ok = RenderWithBrowser(browser, htmlPath, outPath, EdgeProfileDir);
            if (!ok)
            {
                // 换一个全新临时 profile 再试一次，避免残留进程或并发启动占用同一个 profile
                string tmpProfile = Path.Combine(WorkDir, "edge_profile_retry_" + Guid.NewGuid().ToString("N"));
                try { Directory.CreateDirectory(tmpProfile); } catch { }
                ok = RenderWithBrowser(browser, htmlPath, outPath, tmpProfile);
                try { Directory.Delete(tmpProfile, true); } catch { }
            }
            try { if (File.Exists(htmlPath)) File.Delete(htmlPath); } catch { }
            if (!ok)
            {
                Fail("图片渲染失败（无头浏览器未生成文件），请稍后重试。");
                return 1;
            }
            try
            {
                string dir = Path.GetDirectoryName(outPath);
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) Directory.CreateDirectory(dir);
            }
            catch { }
            long size = 0;
            try { size = new FileInfo(outPath).Length; } catch { }
            Status("已生成图片（" + summaryName + "，1280×720，约 " + (size / 1024) + " KB）：" + outPath);
            Out("IMAGE|" + outPath);
            Hint("green", "图片已生成：" + Path.GetFileName(outPath));
            return 0;
        }
    }
}