Imports System.Globalization
Imports System.Security.Cryptography
Imports System.Text.RegularExpressions
Imports Microsoft.Win32

''' <summary>
''' 每次启动时，从本机各启动器留下的登录缓存中获取正版账号信息（官方 PCL、SJMCL、官方 Minecraft 启动器等），
''' 只要比 PCL+ 当前的凭证更新、且还没过期，就自动导入。
''' 这样不需要自己配置 Client ID，也能直接用本机登录过的正版账号。
''' </summary>
Friend Module ModLoginImport

    Private Class AccountCandidate
        Public Source As String
        Public Name As String
        Public Uuid As String
        Public AccessToken As String
        Public RefreshToken As String
        Public ProfileJson As String
        Public ExpiresAt As Long
        Public LoginMs As JObject
    End Class

    Private ReadOnly IdentifyRegex As New Regex("识别码[：:]\s*([0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4})")

    ''' <summary>每次启动器启动时调用一次。</summary>
    Friend Sub ApplyOnStartup()
        Try
            Dim currentExpires As Long = 0
            Try
                currentExpires = Settings.Get(Of Long)("CacheMsV2Expires")
            Catch
            End Try
            Dim nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
            Dim candidates As New List(Of AccountCandidate)
            Try
                Dim c = ReadFromOfficialPcl()
                If c IsNot Nothing Then candidates.Add(c)
            Catch ex As Exception
                Logger.Warn(ex, "读取官方 PCL 的正版缓存失败")
            End Try
            Try
                Dim c = ReadFromSjmcl()
                If c IsNot Nothing Then candidates.Add(c)
            Catch ex As Exception
                Logger.Warn(ex, "读取 SJMCL 的账号缓存失败")
            End Try
            Try
                Dim c = ReadFromOfficialLauncher()
                If c IsNot Nothing Then candidates.Add(c)
            Catch ex As Exception
                Logger.Warn(ex, "读取官方启动器的账号缓存失败")
            End Try
            Dim best = candidates.Where(Function(c) c.ExpiresAt > currentExpires AndAlso c.ExpiresAt > nowUnix).
                                  OrderByDescending(Function(c) c.ExpiresAt).FirstOrDefault()
            If best Is Nothing Then Return

            '写入 PCL+ 的登录缓存
            Settings.Set("CacheMsV2Name", best.Name)
            Settings.Set("CacheMsV2Uuid", best.Uuid)
            Settings.Set("CacheMsV2Access", best.AccessToken)
            Settings.Set("CacheMsV2OAuthRefresh", If(best.RefreshToken, ""))
            Settings.Set("CacheMsV2ProfileJson", If(best.ProfileJson, ""))
            Settings.Set("CacheMsV2Expires", best.ExpiresAt)
            Try
                Dim msJson As JObject = Nothing
                Dim raw = Settings.Get(Of String)("LoginMsJson")
                If Not String.IsNullOrWhiteSpace(raw) Then msJson = TryCast(JToken.Parse(raw), JObject)
                If msJson Is Nothing Then msJson = New JObject()
                If best.LoginMs IsNot Nothing Then
                    For Each p In best.LoginMs.Properties()
                        msJson(p.Name) = p.Value
                    Next
                ElseIf Not String.IsNullOrWhiteSpace(best.RefreshToken) Then
                    msJson(best.Name) = best.RefreshToken
                End If
                Settings.Set("LoginMsJson", msJson.ToString(Newtonsoft.Json.Formatting.None))
            Catch ex As Exception
                Logger.Warn(ex, "合并正版账号列表失败")
            End Try
            Logger.Info($"已从{best.Source}获取到本机登录过的正版账号：{best.Name}（有效期至 {DateTimeOffset.FromUnixTimeSeconds(best.ExpiresAt).LocalDateTime:yyyy-MM-dd HH:mm}）")
        Catch ex As Exception
            Logger.Warn(ex, "自动获取本机正版账号信息失败")
        End Try
    End Sub

    '================ 官方 PCL（注册表缓存） ================

    Private Function ReadRegistryValues(folder As String) As Dictionary(Of String, String)
        Dim dict As New Dictionary(Of String, String)
        Using key = Registry.CurrentUser.OpenSubKey("Software\" & folder)
            If key Is Nothing Then Return dict
            For Each name In key.GetValueNames()
                Try
                    Dim v = key.GetValue(name)
                    If v IsNot Nothing Then dict(name) = v.ToString()
                Catch
                End Try
            Next
        End Using
        Return dict
    End Function

    Private Function ReadFromOfficialPcl() As AccountCandidate
        Dim vals = ReadRegistryValues("PCL")
        If Not vals.ContainsKey("CacheMsV2Name") OrElse Not vals.ContainsKey("CacheMsV2Access") Then Return Nothing
        Dim ident = ResolveOfficialIdentify(vals)
        If ident = "" Then Return Nothing
        Dim name = DecryptPclValue(vals("CacheMsV2Name"), ident)
        If String.IsNullOrWhiteSpace(name) Then Return Nothing
        Dim uuid = If(vals.ContainsKey("CacheMsV2Uuid"), DecryptPclValue(vals("CacheMsV2Uuid"), ident), "")
        Dim access = DecryptPclValue(vals("CacheMsV2Access"), ident)
        Dim refresh = If(vals.ContainsKey("CacheMsV2OAuthRefresh"), DecryptPclValue(vals("CacheMsV2OAuthRefresh"), ident), "")
        Dim profile = If(vals.ContainsKey("CacheMsV2ProfileJson"), DecryptPclValue(vals("CacheMsV2ProfileJson"), ident), "")
        Dim loginMs As JObject = Nothing
        If vals.ContainsKey("LoginMsJson") Then
            Try
                loginMs = TryCast(JToken.Parse(DecryptPclValue(vals("LoginMsJson"), ident)), JObject)
            Catch
            End Try
        End If
        Dim expires As Long = 0
        If vals.ContainsKey("CacheMsV2Expires") AndAlso vals("CacheMsV2Expires") <> "" Then
            Try
                expires = Long.Parse(DecryptPclValue(vals("CacheMsV2Expires"), ident))
            Catch
            End Try
        End If
        If expires <= 0 Then expires = GetExpiresFromJwt(access)
        Return New AccountCandidate With {.Source = "官方 PCL", .Name = name, .Uuid = uuid, .AccessToken = access,
            .RefreshToken = refresh, .ProfileJson = profile, .ExpiresAt = expires, .LoginMs = loginMs}
    End Function

    Private Function ResolveOfficialIdentify(vals As Dictionary(Of String, String)) As String
        Dim cached = ""
        Try
            cached = Settings.Get(Of String)("CacheLoginImportIdentify")
        Catch
        End Try
        If cached <> "" AndAlso CheckOfficialIdentify(vals, cached) Then Return cached
        Dim fromLog = FindIdentifyInLogs()
        If fromLog <> "" AndAlso CheckOfficialIdentify(vals, fromLog) Then
            Try
                Settings.Set("CacheLoginImportIdentify", fromLog)
            Catch
            End Try
            Return fromLog
        End If
        If CheckOfficialIdentify(vals, "0000-0000-0000-0000") Then Return "0000-0000-0000-0000"
        Return ""
    End Function

    Private Function CheckOfficialIdentify(vals As Dictionary(Of String, String), identify As String) As Boolean
        Try
            Dim name = DecryptPclValue(vals("CacheMsV2Name"), identify)
            Dim access = DecryptPclValue(vals("CacheMsV2Access"), identify)
            If String.IsNullOrWhiteSpace(name) OrElse Not access.StartsWith("eyJ", StringComparison.Ordinal) Then Return False
            For Each ch In name
                If AscW(ch) < 32 OrElse AscW(ch) > 126 Then Return False
            Next
            Return True
        Catch
            Return False
        End Try
    End Function

    Private Function DecryptPclValue(base64 As String, identify As String) As String
        Dim k = GetStableHashCode("PCL" & identify).ToString()
        If k.Length > 8 Then k = k.Substring(0, 8) Else k = k.PadLeft(8, "X"c)
        Dim iv = Encoding.UTF8.GetBytes("95168702")
        Using des As DES = DES.Create()
            Using ms As New MemoryStream()
                Using cs As New CryptoStream(ms, des.CreateDecryptor(Encoding.UTF8.GetBytes(k), iv), CryptoStreamMode.Write)
                    Dim data = Convert.FromBase64String(base64)
                    cs.Write(data, 0, data.Length)
                    cs.FlushFinalBlock()
                    Return Encoding.UTF8.GetString(ms.ToArray())
                End Using
            End Using
        End Using
    End Function

    Private Function GetStableHashCode(str As String) As ULong
        Dim result As ULong = 5381
        For Each v In str
            result = (result << 5) Xor result Xor CUInt(AscW(v))
        Next
        Return result Xor &HA98F501BC684032FUL
    End Function

    ''' <summary>从 Minecraft 的 AccessToken（JWT）里读出过期时间；与 PCL 一致提前 1 小时视作过期。</summary>
    Private Function GetExpiresFromJwt(token As String) As Long
        Try
            If String.IsNullOrWhiteSpace(token) Then Return 0
            Dim parts = token.Split("."c)
            If parts.Length < 2 Then Return 0
            Dim payload = parts(1).Replace("-"c, "+"c).Replace("_"c, "/"c)
            Select Case payload.Length Mod 4
                Case 2 : payload &= "=="
                Case 3 : payload &= "="
            End Select
            Dim json = Encoding.UTF8.GetString(Convert.FromBase64String(payload))
            Dim obj = JObject.Parse(json)
            Dim exp = obj("exp")
            If exp IsNot Nothing Then
                Dim expUnix = exp.Value(Of Long)()
                If expUnix > 0 Then Return expUnix - 3600
            End If
        Catch
        End Try
        Return 0
    End Function

    '================ 从官方 PCL 日志中找识别码 ================

    Private Function FindIdentifyInLogs() As String
        Dim quick As New List(Of String)
        For Each folder In {Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads")}
            If Not String.IsNullOrEmpty(folder) Then quick.Add(folder)
        Next
        For Each root In quick
            If Directory.Exists(root) Then
                Dim hit = FindIdentifyUnder(root, 3)
                If hit <> "" Then Return hit
            End If
        Next
        For Each d In Environment.GetLogicalDrives()
            Try
                If New DriveInfo(d).DriveType <> DriveType.Fixed Then Continue For
            Catch
                Continue For
            End Try
            Dim hit = FindIdentifyUnder(d, 4)
            If hit <> "" Then Return hit
        Next
        Return ""
    End Function

    Private Function FindIdentifyUnder(root As String, maxDepth As Integer) As String
        Dim queue As New Queue(Of KeyValuePair(Of String, Integer))
        queue.Enqueue(New KeyValuePair(Of String, Integer)(root, 0))
        While queue.Count > 0
            Dim cur = queue.Dequeue()
            Dim subs As String()
            Try
                subs = Directory.GetDirectories(cur.Key)
            Catch
                Continue While
            End Try
            For Each subDir In subs
                Dim name = Path.GetFileName(subDir)
                If name.Equals("PCL", StringComparison.OrdinalIgnoreCase) Then
                    Dim hit = ReadIdentifyFromLogs(subDir)
                    If hit <> "" Then Return hit
                End If
                If cur.Value + 1 < maxDepth AndAlso Not IsSkipScanDir(name) Then
                    queue.Enqueue(New KeyValuePair(Of String, Integer)(subDir, cur.Value + 1))
                End If
            Next
        End While
        Return ""
    End Function

    Private Function IsSkipScanDir(name As String) As Boolean
        Select Case name.ToLowerInvariant()
            Case "windows", "$recycle.bin", "system volume information", "winsxs", "node_modules", ".git", "programdata", "perflogs"
                Return True
        End Select
        Return False
    End Function

    Private Function ReadIdentifyFromLogs(dir As String) As String
        For i = 1 To 5
            Dim p = Path.Combine(dir, "Log" & i & ".txt")
            If Not File.Exists(p) Then Continue For
            Try
                Dim head As String
                Using fs As New FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)
                    Dim buf(8191) As Byte
                    Dim n = fs.Read(buf, 0, buf.Length)
                    head = Encoding.UTF8.GetString(buf, 0, n)
                End Using
                Dim m = IdentifyRegex.Match(head)
                If m.Success Then Return m.Groups(1).Value.ToUpperInvariant()
            Catch
            End Try
        Next
        Return ""
    End Function

    '================ SJMCL ================

    Private Function ReadFromSjmcl() As AccountCandidate
        Dim sjmclPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SJMCL\sjmcl.account.json")
        If Not File.Exists(sjmclPath) Then Return Nothing
        Dim text As String
        Try
            text = File.ReadAllText(sjmclPath)
        Catch
            Return Nothing
        End Try
        Dim json As JObject = Nothing
        Try
            json = JsonConvert.DeserializeObject(Of JObject)(text, New JsonSerializerSettings With {.DateParseHandling = DateParseHandling.None})
        Catch
            Return Nothing
        End Try
        If json Is Nothing Then Return Nothing
        Dim players = TryCast(json("players"), JArray)
        If players Is Nothing Then Return Nothing
        Dim best As AccountCandidate = Nothing
        For Each p In players.OfType(Of JObject)()
            Try
                If p("playerType") Is Nothing OrElse Not p("playerType").ToString().Equals("microsoft", StringComparison.OrdinalIgnoreCase) Then Continue For
                Dim access = If(p("accessToken") IsNot Nothing, p("accessToken").ToString(), "")
                If String.IsNullOrWhiteSpace(access) Then Continue For
                Dim name = If(p("name") IsNot Nothing, p("name").ToString(), "")
                Dim uuid = If(p("uuid") IsNot Nothing, p("uuid").ToString(), "")
                If name = "" Then Continue For
                Dim exp = ParseTimeToUnix(If(p("accessTokenExpires") IsNot Nothing, p("accessTokenExpires").ToString(), ""))
                If exp <= 0 Then exp = GetExpiresFromJwt(access)
                Dim c As New AccountCandidate With {
                    .Source = "SJMCL", .Name = name, .Uuid = uuid.Replace("-", ""), .AccessToken = access,
                    .RefreshToken = If(p("refreshToken") IsNot Nothing, p("refreshToken").ToString(), ""),
                    .ProfileJson = BuildMinimalProfile(name, uuid), .ExpiresAt = exp}
                If best Is Nothing OrElse c.ExpiresAt > best.ExpiresAt Then best = c
            Catch
            End Try
        Next
        Return best
    End Function

    '================ 官方 Minecraft 启动器 ================

    Private Function ReadFromOfficialLauncher() As AccountCandidate
        Dim paths As New List(Of String) From {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ".minecraft\launcher_accounts.json"),
            Path.Combine(Environment.GetEnvironmentVariable("LOCALAPPDATA"), "Packages\Microsoft.4297127D64EC6_8wekyb3d8bbwe\LocalState\launcher_accounts_microsoft_store.json")
        }
        Dim best As AccountCandidate = Nothing
        For Each filePath In paths
            If String.IsNullOrEmpty(filePath) OrElse Not File.Exists(filePath) Then Continue For
            Try
                Dim text = File.ReadAllText(filePath)
                Dim json = JsonConvert.DeserializeObject(Of JObject)(text, New JsonSerializerSettings With {.DateParseHandling = DateParseHandling.None})
                If json Is Nothing Then Continue For
                Dim accounts = TryCast(json("accounts"), JObject)
                If accounts Is Nothing Then Continue For
                For Each acc In accounts.Properties()
                    Dim a = TryCast(acc.Value, JObject)
                    If a Is Nothing Then Continue For
                    Dim access = If(a("accessToken") IsNot Nothing, a("accessToken").ToString(), "")
                    If String.IsNullOrWhiteSpace(access) Then Continue For
                    Dim prof = TryCast(a("minecraftProfile"), JObject)
                    If prof Is Nothing Then Continue For
                    Dim name = If(prof("name") IsNot Nothing, prof("name").ToString(), "")
                    Dim uuid = If(prof("id") IsNot Nothing, prof("id").ToString(), "")
                    If name = "" Then Continue For
                    Dim exp = ParseTimeToUnix(If(a("expiresAt") IsNot Nothing, a("expiresAt").ToString(), ""))
                    If exp <= 0 Then exp = GetExpiresFromJwt(access)
                    Dim c As New AccountCandidate With {
                        .Source = "官方 Minecraft 启动器", .Name = name, .Uuid = uuid.Replace("-", ""), .AccessToken = access,
                        .RefreshToken = "", .ProfileJson = BuildMinimalProfile(name, uuid), .ExpiresAt = exp}
                    If best Is Nothing OrElse c.ExpiresAt > best.ExpiresAt Then best = c
                Next
            Catch
            End Try
        Next
        Return best
    End Function

    '================ 工具 ================

    Private Function ParseTimeToUnix(v As String) As Long
        If String.IsNullOrWhiteSpace(v) Then Return 0
        Dim dto As DateTimeOffset
        If DateTimeOffset.TryParse(v, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal Or DateTimeStyles.AdjustToUniversal, dto) Then
            Return dto.ToUnixTimeSeconds()
        End If
        Return 0
    End Function

    Private Function BuildMinimalProfile(name As String, uuid As String) As String
        Dim obj As New JObject From {
            {"id", uuid.Replace("-", "")},
            {"name", name},
            {"skins", New JArray()},
            {"capes", New JArray()}
        }
        Return obj.ToString(Newtonsoft.Json.Formatting.None)
    End Function

''' <summary>
    ''' 手动扫描本机所有来源，返回可读的汇总文本；applyBest=True 时把最合适的一个写入 PCL+ 登录缓存。
    ''' </summary>
    Friend Function ScanAll(Optional applyBest As Boolean = False) As String
        Dim sb As New Text.StringBuilder()
        Dim candidates As New List(Of AccountCandidate)
        Dim nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
        Try
            Dim c = ReadFromOfficialPcl()
            If c IsNot Nothing Then candidates.Add(c)
        Catch ex As Exception
            sb.AppendLine("官方 PCL（注册表缓存，需要识别码）：读取失败 - " & ex.Message)
        End Try
        Try
            Dim c = ReadFromSjmcl()
            If c IsNot Nothing Then candidates.Add(c)
        Catch ex As Exception
            sb.AppendLine("SJMCL（sjmcl.account.json）：读取失败 - " & ex.Message)
        End Try
        Try
            Dim c = ReadFromOfficialLauncher()
            If c IsNot Nothing Then candidates.Add(c)
        Catch ex As Exception
            sb.AppendLine("官方 Minecraft 启动器（launcher_accounts.json）：读取失败 - " & ex.Message)
        End Try
        If candidates.Count = 0 Then
            sb.AppendLine("没有在本机找到可用的明文正版登录信息。")
            sb.AppendLine("支持的来源：官方 Minecraft 启动器、SJMCL（这两个不需要识别码）；官方 PCL 需要其注册表中的识别码才能解密。")
            Return sb.ToString().Trim()
        End If
        Dim best = candidates.Where(Function(c) c.ExpiresAt > nowUnix).OrderByDescending(Function(c) c.ExpiresAt).FirstOrDefault()
        For Each c In candidates
            Dim expireText = If(c.ExpiresAt > 0, DateTimeOffset.FromUnixTimeSeconds(c.ExpiresAt).LocalDateTime.ToString("yyyy-MM-dd HH:mm"), "未知")
            sb.AppendLine($"来源：{c.Source}；账号：{c.Name}；有效期至：{expireText}（{If(c.ExpiresAt > nowUnix, "未过期", "已过期")}）")
        Next
        If applyBest AndAlso best IsNot Nothing Then
            Settings.Set("CacheMsV2Name", best.Name)
            Settings.Set("CacheMsV2Uuid", best.Uuid)
            Settings.Set("CacheMsV2Access", best.AccessToken)
            Settings.Set("CacheMsV2OAuthRefresh", If(best.RefreshToken, ""))
            Settings.Set("CacheMsV2ProfileJson", If(best.ProfileJson, ""))
            Settings.Set("CacheMsV2Expires", best.ExpiresAt)
            Try
                Dim msJson As JObject = Nothing
                Dim raw = Settings.Get(Of String)("LoginMsJson")
                If Not String.IsNullOrWhiteSpace(raw) Then msJson = TryCast(JToken.Parse(raw), JObject)
                If msJson Is Nothing Then msJson = New JObject()
                If best.LoginMs IsNot Nothing Then
                    For Each p In best.LoginMs.Properties()
                        msJson(p.Name) = p.Value
                    Next
                ElseIf Not String.IsNullOrWhiteSpace(best.RefreshToken) Then
                    msJson(best.Name) = best.RefreshToken
                End If
                Settings.Set("LoginMsJson", msJson.ToString(Newtonsoft.Json.Formatting.None))
            Catch ex As Exception
                Logger.Warn(ex, "合并正版账号列表失败")
            End Try
            sb.AppendLine($"已导入：{best.Name}（来自 {best.Source}）")
        ElseIf best Is Nothing Then
            sb.AppendLine("找到的账号均已过期，无法导入。")
        End If
        Return sb.ToString().Trim()
    End Function

End Module
