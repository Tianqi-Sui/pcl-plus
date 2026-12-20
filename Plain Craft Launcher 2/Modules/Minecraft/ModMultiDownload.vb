Imports System.IO
Imports System.Net
Imports System.Net.Http
Imports System.Threading
Imports System.Threading.Tasks

''' <summary>通用多线程下载任务（支持 Range 分块并发 + 实时进度）。</summary>
Public Class MultiDownloadTask

    Public Property Url As String
    Public Property DestPath As String
    Public Property Threads As Integer = 8

    Public Property StatusText As String = ""
    Public Property Progress As Double = 0
    Public Property IsRunning As Boolean = False
    Public Property IsDone As Boolean = False
    Public Property ErrorText As String = ""

    Public Event Updated As Action

    Private _cancel As Boolean = False
    Private _web As HttpClient

    Public Sub Cancel()
        _cancel = True
        StatusText = "正在取消…"
        RaiseEvent Updated()
    End Sub

    Private Sub Report(Optional text As String = Nothing, Optional prog As Double = -1)
        If text IsNot Nothing Then StatusText = text
        If prog >= 0 Then Progress = prog
        RaiseEvent Updated()
    End Sub

    Public Sub Start()
        If IsRunning Then Return
        IsRunning = True : IsDone = False : _cancel = False : ErrorText = "" : Progress = 0
        Task.Run(Sub()
                     Try
                         RunCore()
                         IsDone = True
                     Catch ex As Exception
                         If _cancel Then
                             ErrorText = ""
                             Report("已取消")
                         Else
                             ErrorText = ex.Message
                             Report("下载失败：" & ex.Message)
                         End If
                     Finally
                         IsRunning = False
                         Report()
                     End Try
                 End Sub)
    End Sub

    Private Function NewClient() As HttpClient
        Dim h As New HttpClientHandler()
        Dim c As New HttpClient(h)
        c.Timeout = TimeSpan.FromMinutes(120)
        c.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) PCLPlus/1.0")
        Return c
    End Function

    Private Sub RunCore()
        If String.IsNullOrWhiteSpace(Url) Then Throw New Exception("下载地址不能为空")
        If String.IsNullOrWhiteSpace(DestPath) Then Throw New Exception("保存路径不能为空")
        Dim dir = IO.Path.GetDirectoryName(DestPath)
        If Not String.IsNullOrEmpty(dir) Then Directory.CreateDirectory(dir)

        Using web = NewClient()
            '探测文件大小与是否支持 Range
            Report("正在获取文件信息…")
            Dim total As Long = 0
            Dim supportRange As Boolean = False
            Using req As New HttpRequestMessage(HttpMethod.Get, Url)
                req.Headers.Range = New System.Net.Http.Headers.RangeHeaderValue(0, 0)
                Using resp = web.SendAsync(req, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult()
                    If resp.StatusCode = HttpStatusCode.PartialContent Then
                        supportRange = True
                        If resp.Content.Headers.ContentRange IsNot Nothing AndAlso resp.Content.Headers.ContentRange.Length.HasValue Then
                            total = resp.Content.Headers.ContentRange.Length.Value
                        End If
                    ElseIf resp.IsSuccessStatusCode Then
                        If resp.Content.Headers.ContentLength.HasValue Then total = resp.Content.Headers.ContentLength.Value
                        supportRange = False
                    Else
                        Throw New Exception("服务器返回 " & CInt(resp.StatusCode) & " " & resp.ReasonPhrase)
                    End If
                End Using
            End Using

            If total <= 0 Then
                '没有 Content-Length，退化成单线程流式下载
                RunSingle(web, 0)
                Return
            End If

            Dim n As Integer = Math.Max(1, Math.Min(Math.Min(Threads, 16), CInt(Math.Ceiling(total / (2.0 * 1024 * 1024)))))
            If Not supportRange OrElse total < 1024 * 1024 Then
                RunSingle(web, total)
                Return
            End If
            If n = 1 Then
                RunSingle(web, total)
                Return
            End If

            '分块多线程
            Dim partFiles(n - 1) As String
            Dim totalDownloaded As Long = 0
            Dim lastReport As Long = 0
            Dim tasks As New List(Of Task)
            Dim chunk = total \ n
            For i = 0 To n - 1
                Dim idx = i
                Dim startByte As Long = chunk * i
                Dim endByte As Long = If(i = n - 1, total - 1, chunk * (i + 1) - 1)
                partFiles(i) = DestPath & ".part" & i
                tasks.Add(Task.Run(Sub()
                                       Using w2 = NewClient()
                                           Using req As New HttpRequestMessage(HttpMethod.Get, Url)
                                               req.Headers.Range = New System.Net.Http.Headers.RangeHeaderValue(startByte, endByte)
                                               Using resp = w2.SendAsync(req, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult()
                                                   If Not resp.IsSuccessStatusCode Then Throw New Exception("分块下载失败：HTTP " & CInt(resp.StatusCode))
                                                   Using input = resp.Content.ReadAsStreamAsync().GetAwaiter().GetResult()
                                                       Using fs As New FileStream(partFiles(idx), FileMode.Create, FileAccess.Write, FileShare.ReadWrite, 65536)
                                                           Dim buf(65535) As Byte
                                                           Dim read As Integer
                                                           While True
                                                               If _cancel Then Throw New OperationCanceledException()
                                                               read = input.ReadAsync(buf, 0, buf.Length).GetAwaiter().GetResult()
                                                               If read <= 0 Then Exit While
                                                               fs.Write(buf, 0, read)
                                                               Interlocked.Add(totalDownloaded, read)
                                                               Dim nowTick = Environment.TickCount
                                                               If nowTick - lastReport > 150 Then
                                                                   lastReport = nowTick
                                                                   Dim pct = Math.Min(0.99, CDbl(Interlocked.Read(totalDownloaded)) / total)
                                                                   Report($"多线程下载中（{n} 线程）：{FormatSize(Interlocked.Read(totalDownloaded))} / {FormatSize(total)}（{pct * 100:0.0}%）", pct)
                                                               End If
                                                           End While
                                                       End Using
                                                   End Using
                                               End Using
                                           End Using
                                       End Using
                                       End Sub))
            Next
            Try
                Task.WaitAll(tasks.ToArray())
            Catch ex As AggregateException
                If _cancel Then
                    For Each pf In partFiles
                        Try
                            If File.Exists(pf) Then File.Delete(pf)
                        Catch
                        End Try
                    Next
                    Throw New OperationCanceledException()
                End If
                Throw ex.InnerException
            End Try
            If _cancel Then
                For Each pf In partFiles
                    Try
                        If File.Exists(pf) Then File.Delete(pf)
                    Catch
                    End Try
                Next
                Throw New OperationCanceledException()
            End If

            '合并分块
            Report("正在合并分块…", 0.99)
            Using outFs As New FileStream(DestPath, FileMode.Create, FileAccess.Write, FileShare.None, 1048576)
                For i = 0 To n - 1
                    Using inFs As New FileStream(partFiles(i), FileMode.Open, FileAccess.Read, FileShare.Read)
                        inFs.CopyTo(outFs)
                    End Using
                    Try
                        File.Delete(partFiles(i))
                    Catch
                    End Try
                Next
            End Using
            Report($"下载完成：{IO.Path.GetFileName(DestPath)}（{FormatSize(total)}）", 1)
        End Using
    End Sub

    Private Sub RunSingle(web As HttpClient, total As Long)
        Report("单线程下载中…")
        Using resp = web.GetAsync(Url, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult()
            If Not resp.IsSuccessStatusCode Then Throw New Exception("服务器返回 " & CInt(resp.StatusCode) & " " & resp.ReasonPhrase)
            Using input = resp.Content.ReadAsStreamAsync().GetAwaiter().GetResult()
                Using fs As New FileStream(DestPath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite, 65536)
                    Dim buf(65535) As Byte
                    Dim done As Long = 0
                    Dim read As Integer
                    Dim lastReport As Long = 0
                    While True
                        If _cancel Then Throw New OperationCanceledException()
                        read = input.ReadAsync(buf, 0, buf.Length).GetAwaiter().GetResult()
                        If read <= 0 Then Exit While
                        fs.Write(buf, 0, read)
                        done += read
                        Dim nowTick = Environment.TickCount
                        If total > 0 AndAlso nowTick - lastReport > 150 Then
                            lastReport = nowTick
                            Dim pct = Math.Min(0.99, CDbl(done) / total)
                            Report($"下载中：{FormatSize(done)} / {FormatSize(total)}（{pct * 100:0.0}%）", pct)
                        End If
                    End While
                End Using
            End Using
        End Using
        Report($"下载完成：{IO.Path.GetFileName(DestPath)}", 1)
    End Sub

    Public Shared Function FormatSize(B As Long) As String
        If B >= 1073741824 Then Return (B / 1073741824.0).ToString("0.00") & " GB"
        If B >= 1048576 Then Return (B / 1048576.0).ToString("0.00") & " MB"
        If B >= 1024 Then Return (B / 1024.0).ToString("0.0") & " KB"
        Return B & " B"
    End Function

End Class