Imports System.Collections.Concurrent
Imports System.IO
Imports System.Net.Http
Imports System.Security.Cryptography
Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Media
Imports System.Windows.Media.Imaging

''' <summary>
''' JM 漫画下载器（借鉴 lumasy123/JM-Downloader 所用的 jmcomic 解析方式）：
''' 输入 JM 号 → 解析章节与图片列表 → 多线程下载 → 还原图片切块乱序 → 保存到本地。
''' </summary>
Public Class JmDownloadJob

    Public Property JmId As String = ""
    Public Property SaveRoot As String = ""
    Public Property Threads As Integer = 8

    Public Property StatusText As String = ""
    Public Property Progress As Double = 0
    Public Property IsRunning As Boolean = False
    Public Property IsDone As Boolean = False
    Public Property ErrorText As String = ""
    Public Property FailedCount As Integer = 0

    Public Event Updated As Action

    Private _cancel As Boolean = False
    Private _web As HttpClient
    Private _domain As String = ""
    Private _completed As Integer = 0
    Private _total As Integer = 0
    Private _lastTick As Long = 0

    Private Class JmChapter
        Public PhotoId As String
        Public Index As Integer
        Public Title As String
    End Class

    Private Class JmPhoto
        Public PhotoId As String
        Public ScrambleId As Long
        Public PageArr As New List(Of String)
        Public ImgDomain As String = ""
        Public Query As String = ""
        Public Title As String = ""
    End Class

    Private Class JmImageTask
        Public Url As String
        Public Dest As String
        Public PhotoId As Long
        Public ScrambleId As Long
        Public FileName As String
        Public AltDomains As List(Of String)
    End Class

    Public Sub Cancel()
        _cancel = True
        SafeReport("正在取消…")
    End Sub

    Private Sub SafeReport(Optional text As String = Nothing, Optional prog As Double = -1)
        If text IsNot Nothing Then StatusText = text
        If prog >= 0 Then Progress = prog
        RaiseEvent Updated()
    End Sub

    Public Sub Start()
        If IsRunning Then Return
        Dim idText = If(JmId, "").Trim()
        If idText = "" Then
            StatusText = "请输入 JM 号"
            RaiseEvent Updated()
            Return
        End If
        If SaveRoot = "" Then SaveRoot = Paths.Base & "PCL\JMDownload"
        IsRunning = True : IsDone = False : ErrorText = "" : _cancel = False : Progress = 0 : FailedCount = 0
        Task.Run(Sub()
                     Try
                         RunCore(idText)
                         IsDone = True
                     Catch ex As Exception
                         If _cancel Then
                             ErrorText = ""
                             SafeReport("已取消")
                         Else
                             ErrorText = ex.Message
                             SafeReport("下载失败：" & ex.Message)
                         End If
                     Finally
                         IsRunning = False
                         SafeReport()
                     End Try
                 End Sub)
    End Sub

    Private Function NewWeb() As HttpClient
        Dim h As New HttpClientHandler With {.AutomaticDecompression = DecompressionMethods.GZip Or DecompressionMethods.Deflate}
        If _web IsNot Nothing Then Return _web
        Dim c As New HttpClient(h)
        c.Timeout = TimeSpan.FromSeconds(40)
        c.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0.0.0 Safari/537.36")
        c.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Language", "zh-CN,zh;q=0.9")
        _web = c
        Return c
    End Function

    Private Function GetString(Url As String, Referer As String) As String
        For attempt = 1 To 3
            Try
                Using req As New HttpRequestMessage(HttpMethod.Get, Url)
                    If Not String.IsNullOrEmpty(Referer) Then req.Headers.TryAddWithoutValidation("Referer", Referer)
                    req.Headers.TryAddWithoutValidation("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8")
                    Dim resp = NewWeb().SendAsync(req).GetAwaiter().GetResult()
                    If Not resp.IsSuccessStatusCode Then
                        Throw New Exception("HTTP " & CInt(resp.StatusCode))
                    End If
                    Return resp.Content.ReadAsStringAsync().GetAwaiter().GetResult()
                End Using
            Catch ex As Exception
                If attempt = 3 Then Throw
                Thread.Sleep(600 * attempt)
            End Try
        Next
        Return ""
    End Function

    '================ 域名发现 ================

    Private Function DiscoverDomains() As List(Of String)
        Dim result As New List(Of String)
        Try
            Dim html = GetString("https://jmcomicgo.org", "")
            For Each m In Regex.Matches(html, "https?://([A-Za-z0-9.-]+)(/[A-Za-z0-9_-]+)?")
                Dim host = m.Groups(1).Value
                Dim subPath = m.Groups(2).Value
                If host.Contains("jmcomicgo.org") Then Continue For
                If Not (host.Contains("jm") OrElse host.Contains("comic")) Then Continue For
                If host.Contains(".") = False Then Continue For
                Dim d = host & subPath
                If Not result.Contains(d) Then result.Add(d)
            Next
        Catch ex As Exception
            Logger.Warn(ex, "[JM] 从发布页获取域名失败")
        End Try
        Try
            '永久跳转页
            Dim cur = "https://jm365.work/3YeBdF"
            For i = 1 To 6
                Using handler As New HttpClientHandler With {.AllowAutoRedirect = False}
                    Using c As New HttpClient(handler)
                        c.Timeout = TimeSpan.FromSeconds(15)
                        c.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 Chrome/124.0.0.0 Safari/537.36")
                        Using resp = c.GetAsync(cur).GetAwaiter().GetResult()
                            Dim code = CInt(resp.StatusCode)
                            If code = 301 OrElse code = 302 OrElse code = 307 OrElse code = 308 Then
                                Dim loc = resp.Headers.Location
                                If loc Is Nothing Then Exit For
                                If loc.IsAbsoluteUri Then
                                    If code = 302 OrElse code = 307 Then
                                        If loc.Host.Contains("jm") OrElse loc.Host.Contains("comic") Then
                                            Dim d = loc.Host & loc.AbsolutePath.TrimEnd("/"c)
                                            If Not result.Contains(d) Then result.Insert(0, d)
                                        End If
                                        Exit For
                                    End If
                                    cur = loc.AbsoluteUri
                                Else
                                    cur = New Uri(New Uri(cur), loc).AbsoluteUri
                                End If
                            Else
                                Exit For
                            End If
                        End Using
                    End Using
                End Using
            Next
        Catch ex As Exception
            Logger.Warn(ex, "[JM] 从跳转页获取域名失败")
        End Try
        Return result
    End Function

    Private Function FindWorkingDomain(JmId As String) As String
        SafeReport("正在寻找可用的 JM 网站域名…")
        Dim domains = DiscoverDomains()
        For Each d In domains
            If _cancel Then Throw New OperationCanceledException()
            Try
                Dim url = "https://" & d & "/album/" & JmId
                Dim html = GetString(url, "https://" & d & "/")
                html = ExpandBase64Html(html)
                If html.Contains("var scramble_id") OrElse html.Contains("book-name") Then Return d
            Catch
            End Try
        Next
        Return ""
    End Function

    Private Function ExpandBase64Html(html As String) As String
        Dim m = Regex.Match(html, "base64DecodeUtf8\(""([^""]+)""\)")
        If m.Success Then
            Try
                Return Encoding.UTF8.GetString(Convert.FromBase64String(m.Groups(1).Value))
            Catch
            End Try
        End If
        Return html
    End Function

    '================ 解析 ================

    Private Function CleanHtmlText(s As String) As String
        Dim t = Regex.Replace(s, "<[^>]+>", "")
        t = t.Replace("&amp;", "&").Replace("&lt;", "<").Replace("&gt;", ">").Replace("&quot;", """")
        Return t.Trim()
    End Function

    Private Function SafeFileName(s As String) As String
        If String.IsNullOrWhiteSpace(s) Then Return "untitled"
        Dim invalid = IO.Path.GetInvalidFileNameChars()
        Dim sb As New StringBuilder()
        For Each ch In s.Trim()
            If invalid.Contains(ch) Then sb.Append("_") Else sb.Append(ch)
        Next
        Dim r = sb.ToString().Trim().TrimEnd("."c)
        If r = "" Then r = "untitled"
        If r.Length > 60 Then r = r.Substring(0, 60)
        Return r
    End Function

    Private Function ParseAlbum(html As String, JmId As String, ByRef albumName As String, ByRef scrambleId As Long) As List(Of JmChapter)
        Dim chapters As New List(Of JmChapter)
        Dim m = Regex.Match(html, "var scramble_id = (\d+);")
        If m.Success Then scrambleId = Long.Parse(m.Groups(1).Value)
        m = Regex.Match(html, "id=""book-name""[^>]*?>([\s\S]*?)<")
        If m.Success Then albumName = CleanHtmlText(m.Groups(1).Value)
        For Each mm In Regex.Matches(html, "data-album=""(\d+)""[^>]*>[\s\S]*?第(\d+)[话話]([\s\S]*?)<[\s\S]*?>")
            Dim idx As Integer = 1
            Integer.TryParse(mm.Groups(2).Value, idx)
            chapters.Add(New JmChapter With {.PhotoId = mm.Groups(1).Value, .Index = idx, .Title = CleanHtmlText(mm.Groups(3).Value)})
        Next
        chapters = chapters.OrderBy(Function(c) c.Index).ToList()
        If chapters.Count = 0 Then
            chapters.Add(New JmChapter With {.PhotoId = JmId, .Index = 1, .Title = albumName})
        End If
        Return chapters
    End Function

    Private Function ParsePhoto(html As String, PhotoId As String) As JmPhoto
        Dim p As New JmPhoto With {.PhotoId = PhotoId}
        Dim m = Regex.Match(html, "var scramble_id = (\d+);")
        If m.Success Then p.ScrambleId = Long.Parse(m.Groups(1).Value)
        m = Regex.Match(html, "<title>([\s\S]*?)\|")
        If m.Success Then p.Title = CleanHtmlText(m.Groups(1).Value)
        m = Regex.Match(html, "var page_arr = (.*?);")
        If Not m.Success Then Throw New Exception("章节 " & PhotoId & " 页面里没有找到图片列表（可能被限制访问或需要代理）")
        Dim arr = TryCast(JToken.Parse(m.Groups(1).Value.Trim()), JArray)
        If arr Is Nothing Then Throw New Exception("章节 " & PhotoId & " 图片列表解析失败")
        For Each t In arr
            p.PageArr.Add(t.ToString())
        Next
        '从 data-original 或 src 中取图床域名与查询参数
        Dim dm = Regex.Match(html, "data-original=""(https?://[^""]+)""")
        If Not dm.Success Then dm = Regex.Match(html, "data-original=""(/media/photos/[^""]+)""")
        If dm.Success Then
            Dim raw = dm.Groups(1).Value
            If raw.StartsWithF("http") Then
                Try
                    Dim u As New Uri(raw)
                    p.ImgDomain = u.Authority
                    p.Query = u.Query
                Catch
                End Try
            Else
                Dim qIdx = raw.IndexOf("?"c)
                If qIdx >= 0 Then p.Query = raw.Substring(qIdx)
            End If
        End If
        If p.ImgDomain = "" Then
            Dim dm2 = Regex.Match(html, "src=""https?://([^/""]+)/media/")
            If dm2.Success Then p.ImgDomain = dm2.Groups(1).Value
        End If
        Return p
    End Function

    Private Function GetScrambleNum(scrambleId As Long, aid As Long, FileName As String) As Integer
        Dim ext = IO.Path.GetExtension(FileName).ToLower()
        If ext = ".gif" Then Return 0
        If aid < scrambleId Then Return 0
        If aid < 268850 Then Return 10
        Dim x As Integer = If(aid < 421926, 10, 8)
        Dim md5Hex As String
        Using md5Tool = MD5.Create()
            Dim hash = md5Tool.ComputeHash(Encoding.UTF8.GetBytes(aid.ToString() & FileName))
            Dim sb As New StringBuilder()
            For Each b In hash
                sb.Append(b.ToString("x2"))
            Next
            md5Hex = sb.ToString()
        End Using
        Dim last = AscW(md5Hex(md5Hex.Length - 1))
        Return (last Mod x) * 2 + 2
    End Function

    ''' <summary>还原 JM 图片的分块乱序，并转成 jpg。num<=0 时返回 Nothing（无需处理）。</summary>
    Friend Shared Function DecodeScrambledImage(bytes As Byte(), Num As Integer, ByRef OutExt As String) As Byte()
        OutExt = ".jpg"
        If Num <= 0 Then Return Nothing
        Using ms As New IO.MemoryStream(bytes)
            Dim decoder = BitmapDecoder.Create(ms, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad)
            Dim frame = decoder.Frames(0)
            Dim src As BitmapSource = frame
            If frame.Format <> PixelFormats.Bgra32 Then src = New FormatConvertedBitmap(frame, PixelFormats.Bgra32, Nothing, 0)
            Dim w = src.PixelWidth
            Dim h = src.PixelHeight
            Dim stride = w * 4
            Dim srcBuf(stride * h - 1) As Byte
            src.CopyPixels(srcBuf, stride, 0)
            Dim dstBuf(stride * h - 1) As Byte
            Dim over = h Mod Num
            Dim moveBase = h \ Num
            For i = 0 To Num - 1
                Dim move = moveBase
                Dim ySrc = h - moveBase * (i + 1) - over
                Dim yDst = moveBase * i
                If i = 0 Then
                    move += over
                Else
                    yDst += over
                End If
                Buffer.BlockCopy(srcBuf, ySrc * stride, dstBuf, yDst * stride, move * stride)
            Next
            Dim outSrc = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, Nothing, dstBuf, stride)
            Dim enc As New JpegBitmapEncoder With {.QualityLevel = 92}
            enc.Frames.Add(BitmapFrame.Create(outSrc))
            Using outMs As New IO.MemoryStream()
                enc.Save(outMs)
                Return outMs.ToArray()
            End Using
        End Using
    End Function

    '================ 主流程 ================

    Private Sub RunCore(JmId As String)
        _domain = FindWorkingDomain(JmId)
        If _domain = "" Then Throw New Exception("没有找到可用的 JM 网站域名（网络被拦截或发布页无法访问）")
        Dim referer = "https://" & _domain & "/"
        SafeReport($"已找到域名 {_domain}，正在读取漫画信息…")
        Dim albumHtml = ExpandBase64Html(GetString(referer & "album/" & JmId, referer))
        Dim albumName As String = "JM" & JmId
        Dim albumScramble As Long = 0
        Dim chapters = ParseAlbum(albumHtml, JmId, albumName, albumScramble)
        SafeReport($"《{albumName}》共 {chapters.Count} 话，正在解析图片列表…")

        Dim tasks As New List(Of JmImageTask)
        Dim altDomains As New List(Of String)
        For Each d In DiscoverDomains()
            Dim host = d.Split("/"c)(0)
            If host <> _domain AndAlso Not altDomains.Contains(host) Then altDomains.Add(host)
        Next
        Dim baseDir = IO.Path.Combine(SaveRoot, "JM" & JmId, SafeFileName(albumName))
        For Each ch In chapters
            If _cancel Then Throw New OperationCanceledException()
            Dim photoUrl = referer & "photo/" & ch.PhotoId
            Dim photoHtml = ExpandBase64Html(GetString(photoUrl, referer))
            Dim photo = ParsePhoto(photoHtml, ch.PhotoId)
            If photo.ScrambleId = 0 Then photo.ScrambleId = albumScramble
            If photo.ImgDomain = "" Then photo.ImgDomain = _domain
            Dim chDir = IO.Path.Combine(baseDir, ch.Index.ToString("00") & " " & SafeFileName(If(ch.Title <> "", ch.Title, photo.Title)))
            Dim pageIndex As Integer = 0
            For Each fileName In photo.PageArr
                pageIndex += 1
                Dim fname = fileName
                Dim url = "https://" & photo.ImgDomain & "/media/photos/" & photo.PhotoId & "/" & fname & photo.Query
                tasks.Add(New JmImageTask With {
                    .Url = url, .Dest = IO.Path.Combine(chDir, pageIndex.ToString("000") & ".jpg"),
                    .PhotoId = Long.Parse(photo.PhotoId), .ScrambleId = photo.ScrambleId, .FileName = fname,
                    .AltDomains = altDomains
                })
            Next
            SafeReport($"《{albumName}》第 {ch.Index} 话：{photo.PageArr.Count} 张图片")
        Next

        _total = tasks.Count
        _completed = 0
        If _total = 0 Then Throw New Exception("没有解析到任何图片")
        Directory.CreateDirectory(baseDir)
        SafeReport($"开始多线程下载：共 {_total} 张图片（{Math.Min(Threads, 16)} 线程）", 0)

        Dim queue As New ConcurrentQueue(Of JmImageTask)(tasks)
        Dim workerCount As Integer = Math.Max(1, Math.Min(Threads, 16))
        Dim workers As New List(Of Task)
        For i = 1 To workerCount
            workers.Add(Task.Run(Sub()
                                     SafeReport()
                                     Dim item As JmImageTask = Nothing
                                     While queue.TryDequeue(item)
                                         If _cancel Then Exit While
                                         Try
                                             DownloadImage(item)
                                         Catch ex As Exception
                                             Interlocked.Increment(FailedCount)
                                             Logger.Warn($"[JM] 图片下载失败 {item.Url}：{ex.Message}")
                                         Finally
                                             Interlocked.Increment(_completed)
                                             ReportProgress(albumName)
                                         End Try
                                     End While
                                 End Sub))
        Next
        Try
            Task.WaitAll(workers.ToArray())
        Catch ex As AggregateException
            Throw ex.InnerException
        End Try
        If _cancel Then Throw New OperationCanceledException()
        Dim tail = If(FailedCount > 0, $"，失败 {FailedCount} 张", "")
        SafeReport($"下载完成：《{albumName}》共 {_total} 张{tail} → {baseDir}", 1)
    End Sub

    Private Sub ReportProgress(albumName As String)
        Dim nowTick = Environment.TickCount
        If nowTick - _lastTick < 150 AndAlso _completed < _total Then Return
        _lastTick = nowTick
        Dim pct = If(_total > 0, Math.Min(0.99, CDbl(_completed) / _total), 0)
        SafeReport($"正在下载《{albumName}》：{_completed} / {_total}（{pct * 100:0.0}%）", pct)
    End Sub

    Private Sub DownloadImage(item As JmImageTask)
        Dim bytes As Byte() = Nothing
        Dim lastErr As Exception = Nothing
        For attempt = 1 To 3
            If _cancel Then Throw New OperationCanceledException()
            Try
                Using req As New HttpRequestMessage(HttpMethod.Get, item.Url)
                    req.Headers.TryAddWithoutValidation("Referer", "https://" & _domain & "/")
                    req.Headers.TryAddWithoutValidation("Accept", "image/avif,image/webp,image/apng,image/*,*/*;q=0.8")
                    Using resp = NewWeb().SendAsync(req, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult()
                        If Not resp.IsSuccessStatusCode Then Throw New Exception("HTTP " & CInt(resp.StatusCode))
                        bytes = resp.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult()
                    End Using
                End Using
                If bytes IsNot Nothing AndAlso bytes.Length > 0 Then Exit For
            Catch ex As Exception
                lastErr = ex
                Thread.Sleep(400 * attempt)
            End Try
        Next
        If bytes Is Nothing OrElse bytes.Length = 0 Then Throw New Exception("下载失败：" & If(lastErr?.Message, "空内容"))

        Dim dir = IO.Path.GetDirectoryName(item.Dest)
        If Not Directory.Exists(dir) Then Directory.CreateDirectory(dir)
        Dim ext = IO.Path.GetExtension(item.FileName).ToLower()
        Dim num = GetScrambleNum(item.ScrambleId, item.PhotoId, item.FileName)
        If num <= 0 Then
            '无需解密：保留原始格式
            Dim rawDest = IO.Path.ChangeExtension(item.Dest, If(ext = "", ".jpg", ext))
            IO.File.WriteAllBytes(rawDest, bytes)
            Return
        End If
        Try
            Dim outExt = ".jpg"
            Dim decoded = DecodeScrambledImage(bytes, num, outExt)
            If decoded Is Nothing Then
                IO.File.WriteAllBytes(IO.Path.ChangeExtension(item.Dest, If(ext = "", ".jpg", ext)), bytes)
            Else
                IO.File.WriteAllBytes(item.Dest, decoded)
            End If
        Catch ex As Exception
            '本机没有对应图片解码器（例如缺少 WebP 扩展）时，保留原始数据并加后缀说明
            If ext = ".gif" Then
                IO.File.WriteAllBytes(IO.Path.ChangeExtension(item.Dest, ".gif"), bytes)
            Else
                IO.File.WriteAllBytes(IO.Path.ChangeExtension(item.Dest, If(ext = "", ".jpg", ext)), bytes)
                Logger.Warn("[JM] 图片切块还原失败（可能缺少 WebP 解码器），已保存原始图片：" & ex.Message)
            End If
        End Try

    End Sub

End Class