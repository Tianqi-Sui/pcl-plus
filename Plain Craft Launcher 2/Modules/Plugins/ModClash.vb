Imports System.IO
Imports System.IO.Compression
Imports System.Net.Http
Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Threading
Imports Microsoft.Win32

Friend Class ClashProfile
    Public Uid As String
    Public Name As String
    Public Url As String
    Public FilePath As String
    Public FromVerge As Boolean
End Class

''' <summary>
''' 仿 Clash Verge 的网络管家：读取 Clash Verge 的订阅（profiles.yaml / profiles 目录），
''' 用 Clash Verge 自带的 mihomo 核心启动代理，提供 VPN 开关、切换订阅、选择节点、测延迟。
''' 配置写入 PCL\Plugins\Clash 目录，不会改动 Clash Verge 自己的配置。
''' </summary>
Friend Module ModClash

    Friend Const CorePort As Integer = 17897
    Friend Const ControllerAddr As String = "127.0.0.1:19090"
    Friend Const ControllerSecret As String = "pclplus"
    Private Const DelayTestUrl As String = "http://www.gstatic.com/generate_204"

    Private _process As Process
    Private _web As HttpClient
    Private _api As HttpClient

    Private Declare Function InternetSetOption Lib "wininet.dll" Alias "InternetSetOptionW" (hInternet As IntPtr, dwOption As Integer, lpBuffer As IntPtr, dwBufferLength As Integer) As Boolean

    Friend Function ClashDir() As String
        Return Paths.Base & "PCL\Plugins\Clash\"
    End Function

    Friend Function VergeDir() As String
        Return Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData) & "\io.github.clash-verge-rev.clash-verge-rev\"
    End Function

    Friend Function FindCore() As String
        Dim list As New List(Of String) From {
            "C:\Program Files\Clash Verge\verge-mihomo.exe",
            "C:\Program Files\Clash Verge\verge-mihomo-alpha.exe",
            "C:\Program Files (x86)\Clash Verge\verge-mihomo.exe",
            "C:\Program Files (x86)\Clash Verge\verge-mihomo-alpha.exe",
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) & "\Programs\Clash Verge\verge-mihomo.exe",
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) & "\Clash Verge\verge-mihomo.exe"
        }
        For Each p In list
            If File.Exists(p) Then Return p
        Next
        Return ""
    End Function

    Friend Function IsAvailable() As Boolean
        Return FindCore() <> ""
    End Function

    Private Function Web() As HttpClient
        If _web Is Nothing Then
            _web = New HttpClient()
            _web.Timeout = TimeSpan.FromSeconds(30)
            _web.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "clash-verge/v2.0")
        End If
        Return _web
    End Function

    Private Function Api() As HttpClient
        If _api Is Nothing Then
            _api = New HttpClient()
            _api.Timeout = TimeSpan.FromSeconds(10)
            _api.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", "Bearer " & ControllerSecret)
        End If
        Return _api
    End Function

    '================ 订阅列表 ================

    Friend Function ReadVergeProfiles() As List(Of ClashProfile)
        Dim list As New List(Of ClashProfile)
        Try
            Dim py = VergeDir() & "profiles.yaml"
            If Not File.Exists(py) Then Return list
            Dim uid = "", typ = "", name = "", fileName = "", url = ""
            Dim Flush = Sub()
                            If uid <> "" AndAlso typ = "remote" Then
                                Dim fname = If(fileName <> "", fileName, uid & ".yaml")
                                list.Add(New ClashProfile With {
                                    .Uid = uid, .Name = If(name <> "", name, uid), .Url = url,
                                    .FilePath = VergeDir() & "profiles\" & fname, .FromVerge = True
                                })
                            End If
                            uid = "" : typ = "" : name = "" : fileName = "" : url = ""
                        End Sub
            For Each rawLine In File.ReadAllLines(py, Encoding.UTF8)
                Dim line = rawLine.TrimEnd()
                If line.StartsWith("- ") AndAlso line.Length > 2 Then
                    Dim body = line.Substring(2).Trim()
                    If body.StartsWithF("uid:") Then
                        Flush.Invoke()
                        uid = body.Substring(4).Trim()
                        Continue For
                    End If
                End If
                If line.StartsWith("  ") AndAlso Not line.StartsWith("   ") Then
                    Dim t = line.Trim()
                    If t.StartsWithF("type:") Then
                        typ = t.Substring(5).Trim()
                    ElseIf t.StartsWithF("name:") Then
                        name = t.Substring(5).Trim()
                    ElseIf t.StartsWithF("file:") Then
                        fileName = t.Substring(5).Trim()
                    ElseIf t.StartsWithF("url:") Then
                        url = t.Substring(4).Trim()
                    End If
                End If
            Next
            Flush.Invoke()
        Catch ex As Exception
            Logger.Warn(ex, "读取 Clash Verge 订阅列表失败")
        End Try
        Return list
    End Function

    Private Function SubsJsonPath() As String
        Return ClashDir() & "subs.json"
    End Function

    Friend Function ReadCustomSubs() As List(Of ClashProfile)
        Dim list As New List(Of ClashProfile)
        Try
            If Not File.Exists(SubsJsonPath()) Then Return list
            Dim arr = TryCast(JToken.Parse(File.ReadAllText(SubsJsonPath(), Encoding.UTF8)), JArray)
            If arr Is Nothing Then Return list
            For Each t In arr
                Dim o = TryCast(t, JObject)
                If o Is Nothing Then Continue For
                Dim uid = If(o("uid"), "").ToString()
                If uid = "" Then Continue For
                list.Add(New ClashProfile With {
                    .Uid = uid, .Name = If(o("name"), uid).ToString(), .Url = If(o("url"), "").ToString(),
                    .FilePath = ClashDir() & "subs\" & uid & ".yaml", .FromVerge = False
                })
            Next
        Catch ex As Exception
            Logger.Warn(ex, "读取自定义订阅失败")
        End Try
        Return list
    End Function

    Private Sub SaveCustomSubs(list As List(Of ClashProfile))
        Dim arr As New JArray()
        For Each p In list
            arr.Add(New JObject From {{"uid", p.Uid}, {"name", p.Name}, {"url", p.Url}})
        Next
        Directory.CreateDirectory(ClashDir())
        File.WriteAllText(SubsJsonPath(), arr.ToString(Newtonsoft.Json.Formatting.Indented), Encoding.UTF8)
    End Sub

    ''' <summary>全部可用订阅：Clash Verge 自身的订阅 + 在 PCL+ 里添加的订阅。</summary>
    Friend Function ListProfiles() As List(Of ClashProfile)
        Dim list = ReadVergeProfiles()
        list.AddRange(ReadCustomSubs())
        Return list
    End Function

    Friend Function AddSubscription(Name As String, Url As String) As ClashProfile
        If String.IsNullOrWhiteSpace(Url) Then Throw New Exception("订阅地址不能为空")
        If Not Url.StartsWithF("http://") AndAlso Not Url.StartsWithF("https://") Then Throw New Exception("订阅地址必须以 http:// 或 https:// 开头")
        Dim uid As String = ""
        Dim rnd As New Random()
        Const chars = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789"
        For i = 1 To 12
            uid &= chars(rnd.Next(chars.Length))
        Next
        Directory.CreateDirectory(ClashDir() & "subs\")
        Dim content = Web().GetStringAsync(Url).GetAwaiter().GetResult()
        If String.IsNullOrEmpty(content) OrElse Not content.Contains("proxies:") Then
            Throw New Exception("这个地址返回的不是有效的 Clash 订阅配置（没有 proxies 字段）")
        End If
        Dim target = ClashDir() & "subs\" & uid & ".yaml"
        File.WriteAllText(target, content, New UTF8Encoding(False))
        Dim custom = ReadCustomSubs()
        Dim prof As New ClashProfile With {.Uid = uid, .Name = If(String.IsNullOrWhiteSpace(Name), "订阅 " & uid.Substring(0, 4), Name.Trim()), .Url = Url, .FilePath = target, .FromVerge = False}
        custom.Add(prof)
        SaveCustomSubs(custom)
        Return prof
    End Function

    Friend Sub RemoveCustomSubscription(Uid As String)
        Dim custom = ReadCustomSubs()
        custom.RemoveAll(Function(p) p.Uid = Uid)
        SaveCustomSubs(custom)
        Try
            Dim f = ClashDir() & "subs\" & Uid & ".yaml"
            If File.Exists(f) Then File.Delete(f)
        Catch
        End Try
        If GetActiveUid() = Uid Then
            Dim first = ListProfiles().FirstOrDefault()
            If first IsNot Nothing Then SetActiveUid(first.Uid) Else SetActiveUid("")
        End If
    End Sub

    '================ 当前订阅 ================

    Private Function StateJsonPath() As String
        Return ClashDir() & "state.json"
    End Function

    Friend Function GetActiveUid() As String
        Try
            If File.Exists(StateJsonPath()) Then
                Dim o = TryCast(JToken.Parse(File.ReadAllText(StateJsonPath(), Encoding.UTF8)), JObject)
                If o IsNot Nothing AndAlso o("profile") IsNot Nothing Then
                    Dim v = o("profile").ToString()
                    If v <> "" Then Return v
                End If
            End If
        Catch
        End Try
        '默认取 Clash Verge 当前订阅
        Try
            Dim py = VergeDir() & "profiles.yaml"
            If File.Exists(py) Then
                For Each line In File.ReadAllLines(py, Encoding.UTF8)
                    If line.StartsWith("current:") Then
                        Dim v = line.Substring(8).Trim()
                        If v <> "" Then Return v
                    End If
                Next
            End If
        Catch
        End Try
        Dim first = ReadVergeProfiles().FirstOrDefault()
        If first IsNot Nothing Then Return first.Uid
        Return ""
    End Function

    Friend Sub SetActiveUid(Uid As String)
        Directory.CreateDirectory(ClashDir())
        Dim o As New JObject()
        If File.Exists(StateJsonPath()) Then
            Try
                Dim old = TryCast(JToken.Parse(File.ReadAllText(StateJsonPath(), Encoding.UTF8)), JObject)
                If old IsNot Nothing Then o = old
            Catch
            End Try
        End If
        o("profile") = If(Uid, "")
        File.WriteAllText(StateJsonPath(), o.ToString(Newtonsoft.Json.Formatting.Indented), Encoding.UTF8)
    End Sub

    '================ 生成运行配置 ================

    Private ReadOnly SkipTopKeys As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
        "mixed-port", "port", "socks-port", "redir-port", "tproxy-port",
        "external-controller", "external-controller-tls", "external-controller-unix", "external-controller-pipe",
        "secret", "allow-lan", "bind-address", "mode", "log-level", "unified-delay", "ipv6",
        "external-doh-server", "authentication"
    }

    Friend Function BuildRuntimeConfig(Raw As String) As String
        Dim sb As New StringBuilder()
        Dim skipping As Boolean = False
        Dim topKeyRegex As New Regex("^([A-Za-z0-9_-]+)\s*:")
        For Each rawLine In Raw.Replace(vbCrLf, vbLf).Replace(vbCr, vbLf).Split(ChrW(10))
            Dim line = rawLine.TrimEnd()
            Dim m = topKeyRegex.Match(line)
            If m.Success Then
                Dim key = m.Groups(1).Value
                skipping = SkipTopKeys.Contains(key)
                If skipping Then Continue For
            ElseIf line.StartsWith("#") OrElse line = "" Then
                '注释与空行总是保留
                skipping = False
            ElseIf skipping Then
                Continue For
            End If
            sb.AppendLine(line)
        Next
        sb.AppendLine()
        sb.AppendLine("external-controller: " & ControllerAddr)
        sb.AppendLine("secret: " & ControllerSecret)
        sb.AppendLine("mixed-port: " & CorePort)
        sb.AppendLine("allow-lan: false")
        sb.AppendLine("mode: rule")
        sb.AppendLine("log-level: warning")
        sb.AppendLine("unified-delay: true")
        Return sb.ToString()
    End Function

    '================ 启动 / 停止 VPN ================

    Friend Function IsRunning() As Boolean
        Return _process IsNot Nothing AndAlso Not _process.HasExited
    End Function

    Friend Function CurrentProfile() As ClashProfile
        Dim uid = GetActiveUid()
        Dim list = ListProfiles()
        Return list.FirstOrDefault(Function(p) p.Uid = uid)
    End Function

    Friend Sub Start()
        If IsRunning() Then
            SetSystemProxy(True)
            Return
        End If
        Dim core = FindCore()
        If core = "" Then Throw New Exception("没有找到 mihomo 核心（verge-mihomo.exe）。请先安装 Clash Verge（含内置核心）。")
        Dim prof = CurrentProfile()
        If prof Is Nothing Then Throw New Exception("没有可用的订阅。请先在 Clash Verge 或本页面添加一个 Clash 订阅。")
        If Not File.Exists(prof.FilePath) Then Throw New Exception("订阅配置文件不存在：" & prof.FilePath)
        Dim raw = File.ReadAllText(prof.FilePath, Encoding.UTF8)
        Dim runtime = BuildRuntimeConfig(raw)
        Directory.CreateDirectory(ClashDir() & "work\")
        Dim runtimePath = ClashDir() & "work\runtime.yaml"
        File.WriteAllText(runtimePath, runtime, New UTF8Encoding(False))

        Dim homeDir = VergeDir()
        If Not Directory.Exists(homeDir & "profiles") Then homeDir = ClashDir() & "work\"
        '注意：路径末尾的反斜杠会和引号一起被当成转义，必须先去掉
        Dim homeArg = homeDir.TrimEnd("\"c)
        Dim runtimeArg = runtimePath.TrimEnd("\"c)
        Dim psi As New ProcessStartInfo(core, "-d """ & homeArg & """ -f """ & runtimeArg & """") With {
            .UseShellExecute = False, .CreateNoWindow = True, .WindowStyle = ProcessWindowStyle.Hidden
        }
        _process = Process.Start(psi)
        '等待控制器就绪（最多 8 秒）
        Dim ready As Boolean = False
        For i = 1 To 80
            If _process.HasExited Then Throw New Exception("mihomo 核心启动失败（进程已退出，退出码 " & _process.ExitCode & "）。可能是订阅配置文件有误。")
            Try
                Api().GetStringAsync("http://" & ControllerAddr & "/version").GetAwaiter().GetResult()
                ready = True
                Exit For
            Catch
            End Try
            Thread.Sleep(100)
        Next
        If Not ready Then
            Try
                If Not _process.HasExited Then _process.Kill()
            Catch
            End Try
            Throw New Exception("mihomo 核心启动超时（控制器没有响应）")
        End If
        SetSystemProxy(True)
    End Sub

    Friend Sub [Stop]()
        Try
            SetSystemProxy(False)
        Catch
        End Try
        Try
            If _process IsNot Nothing AndAlso Not _process.HasExited Then _process.Kill()
        Catch
        End Try
        _process = Nothing
    End Sub

    Friend Sub Shutdown()
        [Stop]()
    End Sub

    Private Sub SetSystemProxy(Enable As Boolean)
        Dim backup = ClashDir() & "proxy_backup.json"
        Using key = Registry.CurrentUser.OpenSubKey("Software\Microsoft\Windows\CurrentVersion\Internet Settings", True)
            If key Is Nothing Then Return
            If Enable Then
                Try
                    If Not File.Exists(backup) Then
                        Dim oldEnable = Convert.ToInt32(key.GetValue("ProxyEnable", 0))
                        '只有原本没开代理时才备份，避免把 17897 自己当成原值
                        If oldEnable = 0 Then
                            Dim o As New JObject From {
                                {"server", If(key.GetValue("ProxyServer"), "").ToString()},
                                {"override", If(key.GetValue("ProxyOverride"), "").ToString()}
                            }
                            Directory.CreateDirectory(ClashDir())
                            File.WriteAllText(backup, o.ToString(Newtonsoft.Json.Formatting.None), Encoding.UTF8)
                        End If
                    End If
                Catch
                End Try
                key.SetValue("ProxyEnable", 1, RegistryValueKind.DWord)
                key.SetValue("ProxyServer", "127.0.0.1:" & CorePort, RegistryValueKind.String)
                key.SetValue("ProxyOverride", "localhost;127.*;10.*;172.16.*;192.168.*;<local>", RegistryValueKind.String)
            Else
                key.SetValue("ProxyEnable", 0, RegistryValueKind.DWord)
                Try
                    If File.Exists(backup) Then
                        Dim o = TryCast(JToken.Parse(File.ReadAllText(backup, Encoding.UTF8)), JObject)
                        If o IsNot Nothing Then
                            Dim srv = o("server").ToString()
                            If srv <> "" Then key.SetValue("ProxyServer", srv, RegistryValueKind.String)
                            Dim ov = o("override").ToString()
                            If ov <> "" Then key.SetValue("ProxyOverride", ov, RegistryValueKind.String)
                        End If
                        File.Delete(backup)
                    End If
                Catch
                End Try
            End If
        End Using
        InternetSetOption(IntPtr.Zero, 39, IntPtr.Zero, 0) 'INTERNET_OPTION_SETTINGS_CHANGED
        InternetSetOption(IntPtr.Zero, 37, IntPtr.Zero, 0) 'INTERNET_OPTION_REFRESH
    End Sub

    '================ 控制器 API：节点 / 延迟 ================

    Private Function ApiRequest(Method As String, ApiPath As String, Optional Body As String = Nothing) As String
        Dim req As New HttpRequestMessage(New HttpMethod(Method), "http://" & ControllerAddr & ApiPath)
        If Body IsNot Nothing Then
            req.Content = New StringContent(Body, Encoding.UTF8, "application/json")
        End If
        Dim resp = Api().SendAsync(req).GetAwaiter().GetResult()
        Dim text = resp.Content.ReadAsStringAsync().GetAwaiter().GetResult()
        If Not resp.IsSuccessStatusCode Then Throw New Exception("控制器返回 " & CInt(resp.StatusCode) & "：" & text)
        Return text
    End Function

    Friend Function GetProxies() As JObject
        Dim text = ApiRequest("GET", "/proxies")
        Return TryCast(JToken.Parse(text)("proxies"), JObject)
    End Function

    Private Function ValToken(t As JToken) As String
        If t Is Nothing Then Return ""
        Return t.ToString()
    End Function

    Private ReadOnly GroupTypes As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
        "Selector", "URLTest", "Fallback", "LoadBalance", "Relay"
    }
    Private ReadOnly NonNodeTypes As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
        "Direct", "Reject", "Pass", "RejectDrop", "Compatible", "Dns"
    }

    ''' <summary>节点组（如「节点选择」），优先返回包含「选择 / Select / PROXY」字样的分组。</summary>
    Friend Function GetGroups(proxies As JObject) As List(Of String)
        Dim result As New List(Of String)
        If proxies Is Nothing Then Return result
        Dim pref As New List(Of String), others As New List(Of String)
        For Each p In proxies.Properties()
            Dim o = TryCast(p.Value, JObject)
            If o Is Nothing Then Continue For
            If Not String.Equals(ValToken(o("type")), "Selector", StringComparison.OrdinalIgnoreCase) Then Continue For
            If p.Name.Equals("GLOBAL", StringComparison.OrdinalIgnoreCase) Then Continue For
            If o("all") Is Nothing Then Continue For
            Dim nm = p.Name
            If nm.Contains("选择") OrElse nm.IndexOf("Select", StringComparison.OrdinalIgnoreCase) >= 0 OrElse nm.Equals("PROXY", StringComparison.OrdinalIgnoreCase) OrElse nm.IndexOf("Proxy", StringComparison.OrdinalIgnoreCase) >= 0 Then
                pref.Add(nm)
            Else
                others.Add(nm)
            End If
        Next
        result.AddRange(pref)
        result.AddRange(others)
        Return result
    End Function

    Friend Function GetGroupNodes(proxies As JObject, Group As String) As List(Of String)
        Dim result As New List(Of String)
        If proxies Is Nothing Then Return result
        Dim g = TryCast(proxies(Group), JObject)
        If g Is Nothing OrElse g("all") Is Nothing Then Return result
        For Each t In g("all")
            Dim nm = t.ToString()
            Dim o = TryCast(proxies(nm), JObject)
            Dim typ = ValToken(If(o Is Nothing, Nothing, o("type")))
            If GroupTypes.Contains(typ) OrElse NonNodeTypes.Contains(typ) Then Continue For
            result.Add(nm)
        Next
        Return result
    End Function

    Friend Function GetSelectedNode(proxies As JObject, Group As String) As String
        If proxies Is Nothing Then Return ""
        Dim g = TryCast(proxies(Group), JObject)
        If g Is Nothing Then Return ""
        Return If(g("now"), "").ToString()
    End Function

    Friend Sub SelectNode(Group As String, Node As String)
        Dim body As New JObject From {{"name", Node}}
        ApiRequest("PUT", "/proxies/" & Uri.EscapeDataString(Group), body.ToString(Newtonsoft.Json.Formatting.None))
    End Sub

    ''' <summary>并发测试一组节点的延迟，返回 节点名 → 延迟（毫秒，-1 表示超时/失败）。</summary>
    Friend Function TestDelays(Nodes As List(Of String), Optional TimeoutMs As Integer = 3000) As Dictionary(Of String, Integer)
        Dim result As New System.Collections.Concurrent.ConcurrentDictionary(Of String, Integer)
        Using sem As New SemaphoreSlim(24)
            Dim tasks As New List(Of Threading.Tasks.Task)
            For Each node In Nodes
                Dim nm = node
                tasks.Add(Threading.Tasks.Task.Run(
                    Sub()
                        sem.Wait()
                        Try
                            Dim delay As Integer = -1
                            Try
                                Dim url = "http://" & ControllerAddr & "/proxies/" & Uri.EscapeDataString(nm) & "/delay?timeout=" & TimeoutMs & "&url=" & Uri.EscapeDataString(DelayTestUrl)
                                Dim text = Api().GetStringAsync(url).GetAwaiter().GetResult()
                                Dim o = TryCast(JToken.Parse(text), JObject)
                                If o IsNot Nothing AndAlso o("delay") IsNot Nothing Then delay = o("delay").Value(Of Integer)()
                            Catch
                                delay = -1
                            End Try
                            result(nm) = delay
                        Finally
                            sem.Release()
                        End Try
                    End Sub))
            Next
            Try
                Threading.Tasks.Task.WaitAll(tasks.ToArray())
            Catch
            End Try
        End Using
        Return New Dictionary(Of String, Integer)(result)
    End Function

End Module