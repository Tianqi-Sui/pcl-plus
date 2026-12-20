Imports System.IO
Imports System.IO.Compression
Imports System.Net.Http
Imports System.Text
Imports System.Xml.Linq

''' <summary>
''' PCL+ 自研插件系统（压缩包格式）：
''' 插件是 .zip / .7z / .rar 压缩包，安装时解压到 PCL\Plugins\插件ID\ 目录。
''' 包内必须包含：set.json（插件名、插件介绍）、Custom.xaml（插件页面与功能），少一个都不得加载；
''' 可选包含 icon.png（图标，没有则用 PCL 图标）以及插件附带包（工具软件、源码等，原样解压到插件目录）。
''' </summary>
Friend Module ModPluginManager

    Friend ReadOnly PluginList As New List(Of LoadedPluginEntry)
    Friend ReadOnly MirrorEntries As New List(Of PluginMirrorEntry)

    Private ReadOnly ToggleState As New Dictionary(Of String, Boolean)
    Private ReadOnly MirrorState As New Dictionary(Of String, Boolean)
    Private ReadOnly PluginEnabledState As New Dictionary(Of String, Boolean)
    Private ReadOnly PluginData As New Dictionary(Of String, Dictionary(Of String, String))

    Friend Event PluginListChanged As EventHandler
    Private IsInited As Boolean = False
    Private IsShutingDown As Boolean = False

    '================ 路径与状态 ================

    Friend Function PluginsRoot() As String
        Return Paths.Base & "PCL\Plugins\"
    End Function

    Friend Function PluginDataDir(PluginId As String) As String
        Return PluginsRoot() & "data\" & PluginId & "\"
    End Function

    Private Function StatePath() As String
        Return PluginsRoot() & "state.json"
    End Function

    Private Function KeyOf(PluginId As String, Id As String) As String
        Return PluginId & "|" & Id
    End Function

    Private Sub LoadState()
        ToggleState.Clear()
        MirrorState.Clear()
        PluginEnabledState.Clear()
        PluginData.Clear()
        Try
            If Not File.Exists(StatePath()) Then Return
            Dim obj = TryCast(JToken.Parse(File.ReadAllText(StatePath(), Encoding.UTF8)), JObject)
            If obj Is Nothing Then Return
            Dim jt = TryCast(obj("toggles"), JObject)
            If jt IsNot Nothing Then
                For Each p In jt.Properties()
                    ToggleState(p.Name) = p.Value.Value(Of Boolean)()
                Next
            End If
            Dim jm = TryCast(obj("mirrors"), JObject)
            If jm IsNot Nothing Then
                For Each p In jm.Properties()
                    MirrorState(p.Name) = p.Value.Value(Of Boolean)()
                Next
            End If
            Dim je = TryCast(obj("enabled"), JObject)
            If je IsNot Nothing Then
                For Each p In je.Properties()
                    PluginEnabledState(p.Name) = p.Value.Value(Of Boolean)()
                Next
            End If
            Dim jd = TryCast(obj("data"), JObject)
            If jd IsNot Nothing Then
                For Each p In jd.Properties()
                    Dim d As New Dictionary(Of String, String)
                    Dim subObj = TryCast(p.Value, JObject)
                    If subObj IsNot Nothing Then
                        For Each sp In subObj.Properties()
                            d(sp.Name) = sp.Value.ToString()
                        Next
                    End If
                    PluginData(p.Name) = d
                Next
            End If
        Catch ex As Exception
            Logger.Warn(ex, "读取插件状态失败")
        End Try
    End Sub

    Private Sub SaveState()
        Try
            Directory.CreateDirectory(PluginsRoot())
            Dim toggles As New JObject()
            For Each kv In ToggleState
                toggles(kv.Key) = kv.Value
            Next
            Dim mirrors As New JObject()
            For Each kv In MirrorState
                mirrors(kv.Key) = kv.Value
            Next
            Dim enabled As New JObject()
            For Each kv In PluginEnabledState
                enabled(kv.Key) = kv.Value
            Next
            Dim data As New JObject()
            For Each kv In PluginData
                Dim d As New JObject()
                For Each skv In kv.Value
                    d(skv.Key) = skv.Value
                Next
                data(kv.Key) = d
            Next
            Dim root As New JObject From {
                {"toggles", toggles},
                {"mirrors", mirrors},
                {"enabled", enabled},
                {"data", data}
            }
            File.WriteAllText(StatePath(), root.ToString(Newtonsoft.Json.Formatting.Indented), Encoding.UTF8)
        Catch ex As Exception
            Logger.Warn(ex, "保存插件状态失败")
        End Try
    End Sub

    '================ 初始化 ================

    Friend Sub Init()
        If IsInited Then Return
        IsInited = True
        Try
            Directory.CreateDirectory(PluginsRoot())
            Directory.CreateDirectory(PluginsRoot() & "data\")
        Catch
        End Try
        LoadState()

        '内置插件（页面同样由 Custom.xaml 定义）
        For Each e In ModPluginBuiltIn.CreateBuiltInEntries()
            Dim v As Boolean
            If Not PluginEnabledState.TryGetValue(e.Id, v) Then v = True
            e.Enabled = v
            PluginList.Add(e)
            If v Then RegisterMirrorsFromXaml(e)
        Next

        '外部插件（文件夹）
        ScanExternalPlugins()
    End Sub

    '================ 外部插件扫描 / 读取 ================

    Private Function SanitizeId(Raw As String) As String
        Dim sb As New StringBuilder()
        For Each ch In If(Raw, "")
            If Char.IsLetterOrDigit(ch) OrElse ch = "_" OrElse ch = "-" Then sb.Append(ch)
        Next
        Dim r = sb.ToString()
        If r = "" Then r = "plugin"
        Return r
    End Function

    Private Const ManifestFileName As String = "set.json"
    Private Const PageFileName As String = "Custom.xaml"

    Private Function GetManifestFile(Dir As String) As String
        Try
            Dim p = Path.Combine(Dir, ManifestFileName)
            If File.Exists(p) Then Return p
        Catch
        End Try
        Return ""
    End Function

    ''' <summary>set.json 与 Custom.xaml 必须同时存在，少一个都不得加载。</summary>
    Private Function HasPluginFiles(Dir As String) As Boolean
        Return GetManifestFile(Dir) <> "" AndAlso File.Exists(Path.Combine(Dir, PageFileName))
    End Function

    Private Function JsonField(obj As JObject, ParamArray names() As String) As String
        For Each n In names
            Dim t = obj(n)
            If t IsNot Nothing AndAlso t.Type <> JTokenType.Null Then
                Dim s = t.ToString().Trim()
                If s <> "" Then Return s
            End If
        Next
        For Each prop In obj.Properties()
            For Each n In names
                If prop.Name.Equals(n, StringComparison.OrdinalIgnoreCase) AndAlso prop.Value.Type <> JTokenType.Null Then
                    Dim s = prop.Value.ToString().Trim()
                    If s <> "" Then Return s
                End If
            Next
        Next
        Return ""
    End Function

    Private Function StripXmlDeclaration(Text As String) As String
        If Text Is Nothing Then Return ""
        Dim t = Text.TrimStart(ChrW(65279), " "c, ControlChars.Cr, ControlChars.Lf, ControlChars.Tab)
        If t.StartsWith("<?xml", StringComparison.OrdinalIgnoreCase) Then
            Dim idx = t.IndexOf("?>", StringComparison.Ordinal)
            If idx >= 0 Then t = t.Substring(idx + 2).TrimStart()
        End If
        Return t
    End Function

    Private Function ReadPluginFolderInfo(Dir As String, Id As String) As LoadedPluginEntry
        Dim e As New LoadedPluginEntry With {.Id = Id, .Dir = Dir, .IsBuiltIn = False, .Name = Id}
        Try
            Dim manifest = GetManifestFile(Dir)
            If manifest = "" Then
                e.LoadError = "缺少插件说明文件 set.json"
                Return e
            End If
            Try
                Dim obj = TryCast(JToken.Parse(File.ReadAllText(manifest, Encoding.UTF8)), JObject)
                If obj Is Nothing Then Throw New Exception("JSON 根节点必须是对象 {}")
                e.Name = JsonField(obj, "name", "title", "插件名")
                e.Description = JsonField(obj, "description", "desc", "插件介绍", "简介")
            Catch ex As Exception
                e.LoadError = "set.json 解析失败：" & ex.Message
            End Try
            If String.IsNullOrEmpty(e.Name) Then e.Name = Id

            Dim xamlPath = Path.Combine(Dir, PageFileName)
            If Not File.Exists(xamlPath) Then
                If e.LoadError = "" Then e.LoadError = "缺少插件页面文件 Custom.xaml"
            Else
                e.XamlText = StripXmlDeclaration(File.ReadAllText(xamlPath, Encoding.UTF8))
                If String.IsNullOrWhiteSpace(e.XamlText) Then
                    If e.LoadError = "" Then e.LoadError = "Custom.xaml 内容为空"
                ElseIf e.LoadError = "" Then
                    Try
                        XDocument.Parse(e.XamlText)
                    Catch ex As Exception
                        e.LoadError = "Custom.xaml 解析失败：" & ex.Message
                    End Try
                End If
            End If

            Dim icon = Path.Combine(Dir, "icon.png")
            If File.Exists(icon) Then e.IconPath = icon
        Catch ex As Exception
            e.LoadError = "读取插件失败：" & ex.Message
        End Try
        Return e
    End Function

    Friend Sub ScanExternalPlugins()
        Try
            If Not Directory.Exists(PluginsRoot()) Then Return
            For Each d In Directory.GetDirectories(PluginsRoot())
                Dim folderName = Path.GetFileName(d)
                If folderName.StartsWith("_") OrElse
                   folderName.Equals("data", StringComparison.OrdinalIgnoreCase) OrElse
                   folderName.Equals("插件模板", StringComparison.OrdinalIgnoreCase) OrElse
                   folderName.Equals("Clash", StringComparison.OrdinalIgnoreCase) Then Continue For
                If Not HasPluginFiles(d) Then Continue For
                Dim id = SanitizeId(folderName)
                If PluginList.Any(Function(x) x.Id = id) Then Continue For
                Dim entry = ReadPluginFolderInfo(d, id)
                Dim v As Boolean
                If Not PluginEnabledState.TryGetValue(id, v) Then v = True
                entry.Enabled = v
                PluginList.Add(entry)
                If v AndAlso entry.LoadError = "" Then RegisterMirrorsFromXaml(entry)
            Next
        Catch ex As Exception
            Logger.Warn(ex, "扫描插件目录失败")
        End Try
    End Sub

    '================ 启用 / 删除 ================

    ''' <summary>重新扫描外部插件目录（用于刷新列表）。</summary>
    Friend Sub RefreshExternalPlugins()
        Try
            Dim removed = PluginList.Where(Function(x) Not x.IsBuiltIn).ToList()
            For Each e In removed
                PluginList.Remove(e)
                MirrorEntries.RemoveAll(Function(m) m.PluginId = e.Id)
            Next
            ScanExternalPlugins()
            SaveState()
        Catch ex As Exception
            Logger.Warn(ex, "刷新插件列表失败")
        End Try
        RaiseEvent PluginListChanged(Nothing, EventArgs.Empty)
    End Sub

    Friend Sub SetPluginEnabled(PluginId As String, Enabled As Boolean)
        Dim entry = PluginList.FirstOrDefault(Function(x) x.Id = PluginId)
        If entry Is Nothing Then Return
        If Not entry.IsBuiltIn AndAlso Enabled AndAlso entry.LoadError <> "" Then
            '重新读取磁盘，相当于重试加载
            Dim fresh = ReadPluginFolderInfo(entry.Dir, entry.Id)
            entry.Name = fresh.Name
            entry.Description = fresh.Description
            entry.XamlText = fresh.XamlText
            entry.IconPath = fresh.IconPath
            entry.LoadError = fresh.LoadError
        End If
        If Not Enabled AndAlso entry.Id = "ClashAgent" Then
            Try
                ModClash.Shutdown()
            Catch
            End Try
        End If
        entry.Enabled = Enabled
        PluginEnabledState(PluginId) = Enabled
        If Enabled AndAlso entry.LoadError = "" Then RegisterMirrorsFromXaml(entry)
        SaveState()
        RaiseEvent PluginListChanged(Nothing, EventArgs.Empty)
    End Sub

    Friend Sub RemovePlugin(PluginId As String)
        Dim entry = PluginList.FirstOrDefault(Function(x) x.Id = PluginId)
        If entry Is Nothing OrElse entry.IsBuiltIn Then Return
        If entry.Id = "ClashAgent" Then
            Try
                ModClash.Shutdown()
            Catch
            End Try
        End If
        Try
            If Not String.IsNullOrEmpty(entry.Dir) AndAlso Directory.Exists(entry.Dir) Then Directory.Delete(entry.Dir, True)
        Catch ex As Exception
            Logger.Warn(ex, "删除插件文件夹失败：" & entry.Dir)
        End Try
        PluginList.Remove(entry)
        ClearPluginRuntimeState(PluginId)
        SaveState()
        RaiseEvent PluginListChanged(Nothing, EventArgs.Empty)
    End Sub

    Private Sub ClearPluginRuntimeState(PluginId As String)
        MirrorEntries.RemoveAll(Function(x) x.PluginId = PluginId)
        PluginEnabledState.Remove(PluginId)
        Dim keys As New List(Of String)
        For Each k In ToggleState.Keys
            If k.StartsWith(PluginId & "|") Then keys.Add(k)
        Next
        For Each k In keys
            ToggleState.Remove(k)
        Next
        keys.Clear()
        For Each k In MirrorState.Keys
            If k.StartsWith(PluginId & "|") Then keys.Add(k)
        Next
        For Each k In keys
            MirrorState.Remove(k)
        Next
        PluginData.Remove(PluginId)
    End Sub

    '================ 镜像（URL 重写）规则 ================

    Friend Function RegisterMirrorRule(PluginId As String, Id As String, MatchPrefix As String, ReplaceWith As String, DefaultOn As Boolean) As Boolean
        If Not MirrorEntries.Any(Function(x) x.PluginId = PluginId AndAlso x.Id = Id) Then
            MirrorEntries.Add(New PluginMirrorEntry With {.PluginId = PluginId, .Id = Id, .MatchPrefix = MatchPrefix, .ReplaceWith = ReplaceWith, .Default = DefaultOn})
        End If
        Dim key = KeyOf(PluginId, Id)
        Dim v As Boolean
        If Not MirrorState.TryGetValue(key, v) Then
            v = DefaultOn
            MirrorState(key) = v
        End If
        Return v
    End Function

    Private Sub RegisterMirrorsFromXaml(entry As LoadedPluginEntry)
        Try
            If String.IsNullOrEmpty(entry.XamlText) Then Return
            Dim doc = XDocument.Parse(entry.XamlText)
            For Each el In doc.Descendants()
                Dim tag = el.Attribute("Tag")
                If tag Is Nothing Then Continue For
                Dim parts = tag.Value.Split("|"c)
                If parts.Length >= 4 AndAlso parts(0).Trim().ToLower() = "mirror" Then
                    Dim def As Boolean = parts.Length > 4 AndAlso parts(4).Trim().ToLower() = "true"
                    RegisterMirrorRule(entry.Id, parts(1).Trim(), parts(2), parts(3), def)
                End If
            Next
        Catch ex As Exception
            Logger.Warn(ex, $"[插件] 扫描 {entry.Id} 的镜像规则失败")
        End Try
    End Sub

    Friend Function IsMirrorOn(entry As PluginMirrorEntry) As Boolean
        Dim p = PluginList.FirstOrDefault(Function(x) x.Id = entry.PluginId)
        If p Is Nothing OrElse Not p.Enabled Then Return False
        Dim v As Boolean
        If MirrorState.TryGetValue(KeyOf(entry.PluginId, entry.Id), v) Then Return v
        Return entry.Default
    End Function

    Friend Sub SetMirrorOn(PluginId As String, Id As String, Value As Boolean)
        MirrorState(KeyOf(PluginId, Id)) = Value
        SaveState()
    End Sub

    '================ 插件自己的开关状态 ================

    Friend Function GetToggleValue(PluginId As String, Id As String, Optional DefaultOn As Boolean = False) As Boolean
        Dim v As Boolean
        If ToggleState.TryGetValue(KeyOf(PluginId, Id), v) Then Return v
        Return DefaultOn
    End Function

    Friend Sub SetToggleValue(PluginId As String, Id As String, Value As Boolean)
        ToggleState(KeyOf(PluginId, Id)) = Value
        SaveState()
    End Sub

    '================ 启动器设置读写（setting 指令用） ================

    Friend Function GetLauncherSettingRaw(Key As String) As Object
        Try
            Return Settings.Get(Of Object)(Key)
        Catch
            Return Nothing
        End Try
    End Function

    Friend Function SettingValueMatches(cur As Object, Raw As String) As Boolean
        If cur Is Nothing Then Return Raw.Trim().ToLower() = "true"
        If TypeOf cur Is Boolean Then Return CBool(cur) = (Raw.Trim().ToLower() = "true")
        Return cur.ToString().Equals(Raw.Trim(), StringComparison.OrdinalIgnoreCase)
    End Function

    Friend Sub SetLauncherSettingRaw(Key As String, RawValue As String)
        Dim oldVal = GetLauncherSettingRaw(Key)
        Dim raw = If(RawValue, "").Trim()
        Dim newVal As Object
        If TypeOf oldVal Is Boolean Then
            newVal = raw.ToLower() = "true"
        ElseIf TypeOf oldVal Is Integer OrElse TypeOf oldVal Is Long Then
            Dim n As Integer
            If Integer.TryParse(raw, n) Then newVal = n Else newVal = oldVal
        ElseIf oldVal Is Nothing AndAlso (raw.ToLower() = "true" OrElse raw.ToLower() = "false") Then
            newVal = raw.ToLower() = "true"
        ElseIf oldVal Is Nothing AndAlso Integer.TryParse(raw, Nothing) Then
            newVal = Integer.Parse(raw)
        Else
            newVal = raw
        End If
        Settings.Set(Key, newVal)
    End Sub

    '================ URL 重写 ================

    Friend Function RewriteUrl(Url As String) As String
        If String.IsNullOrEmpty(Url) Then Return Url
        If MirrorEntries.Count = 0 Then Return Url
        For Each entry In MirrorEntries
            If Not IsMirrorOn(entry) Then Continue For
            If Url.StartsWith(entry.MatchPrefix, StringComparison.OrdinalIgnoreCase) Then
                Return entry.ReplaceWith & Url.Substring(entry.MatchPrefix.Length)
            End If
        Next
        Return Url
    End Function

    '================ 安装（拖入 / 选择文件） ================

    ''' <summary>判断一个文件是不是插件压缩包：zip 内置检查条目；7z/rar 用 7-Zip 列表检查；包含 set.json 或 Custom.xaml 才当作插件包（避免误伤整合包）。</summary>
    Friend Function LooksLikePluginArchive(FilePath As String) As Boolean
        Try
            Dim ext = IO.Path.GetExtension(FilePath).ToLower()
            If ext = ".zip" Then
                Using zip = ZipFile.OpenRead(FilePath)
                    For Each en In zip.Entries
                        Dim nm = en.FullName.Replace("\", "/").TrimEnd("/"c)
                        Dim fn = nm.Split("/"c).Last()
                        If fn.Equals("set.json", StringComparison.OrdinalIgnoreCase) OrElse
                           fn.Equals("Custom.xaml", StringComparison.OrdinalIgnoreCase) Then Return True
                    Next
                End Using
                Return False
            End If
            If ext = ".7z" OrElse ext = ".rar" Then
                Dim seven = Find7z()
                If seven = "" Then Return False
                Dim outp = Run7zList(seven, FilePath)
                Return outp.IndexOf("set.json", StringComparison.OrdinalIgnoreCase) >= 0 OrElse
                       outp.IndexOf("Custom.xaml", StringComparison.OrdinalIgnoreCase) >= 0
            End If
        Catch
        End Try
        Return False
    End Function

    Private Function Run7zList(SevenZip As String, ArchivePath As String) As String
        Try
            Dim psi As New ProcessStartInfo With {
                .FileName = SevenZip,
                .Arguments = "l -ba """ & ArchivePath & """",
                .UseShellExecute = False,
                .CreateNoWindow = True,
                .RedirectStandardOutput = True,
                .StandardOutputEncoding = Encoding.UTF8
            }
            Using p = Process.Start(psi)
                Dim outp = p.StandardOutput.ReadToEnd()
                p.WaitForExit(20000)
                Return outp
            End Using
        Catch
            Return ""
        End Try
    End Function

    ''' <summary>插件页 / 拖拽入口：安装 .zip / .7z / .rar 插件压缩包。成功左下角绿色提示，失败弹出红底「加载失败」并可选确认/重试。</summary>
    Friend Sub InstallFilesFromUi(Paths As IEnumerable(Of String))
        Dim list = Paths.ToList()
        If list.Count = 0 Then Return
        RunInUi(Sub()
                    For Each p In list
                        InstallSingleFromUi(p)
                    Next
                    RaiseEvent PluginListChanged(Nothing, EventArgs.Empty)
                End Sub)
    End Sub

    Private Sub InstallSingleFromUi(ArchivePath As String)
        Try
            If Not File.Exists(ArchivePath) Then Throw New Exception("文件不存在：" & ArchivePath)
            Dim ext = IO.Path.GetExtension(ArchivePath).ToLower()
            If ext <> ".zip" AndAlso ext <> ".7z" AndAlso ext <> ".rar" Then
                Hint("只支持 .zip / .7z / .rar 插件压缩包", HintType.Red)
                Return
            End If
            Directory.CreateDirectory(PluginsRoot())
            Dim id = SanitizeId(Path.GetFileNameWithoutExtension(ArchivePath))
            Dim tmpRoot = PluginsRoot() & "_install_tmp\" & Guid.NewGuid().ToString("N") & "\"
            Dim targetDir = PluginsRoot() & id & "\"
            Try
                ExtractArchive(ArchivePath, tmpRoot)
                Dim src = FindPluginRoot(tmpRoot)
                If src = "" Then Throw New Exception("压缩包里没有找到插件文件：必须同时包含 set.json 和 Custom.xaml，少一个都不得加载")
                Dim probe = ReadPluginFolderInfo(src, id)
                If probe.LoadError <> "" Then Throw New Exception(probe.LoadError)

                '移除旧版本条目（不弹窗、不删旧目录里的用户数据？这里直接覆盖插件目录）
                Dim old = PluginList.FirstOrDefault(Function(x) x.Id = id AndAlso Not x.IsBuiltIn)
                If old IsNot Nothing Then
                    PluginList.Remove(old)
                    MirrorEntries.RemoveAll(Function(x) x.PluginId = id)
                End If
                If Directory.Exists(targetDir) Then Directory.Delete(targetDir, True)
                CopyDirectory(src, targetDir)
            Finally
                Try
                    If Directory.Exists(tmpRoot) Then Directory.Delete(tmpRoot, True)
                Catch
                End Try
            End Try

            Dim entry = ReadPluginFolderInfo(targetDir, id)
            entry.Enabled = True
            PluginEnabledState(id) = True
            PluginList.Add(entry)
            If entry.LoadError = "" Then
                RegisterMirrorsFromXaml(entry)
                SaveState()
                ShowHint($"({entry.Name})成功加载!", True)
                RaiseEvent PluginListChanged(Nothing, EventArgs.Empty)
                Return
            End If
            SaveState()
            RaiseEvent PluginListChanged(Nothing, EventArgs.Empty)
            Dim r = MyMsgBox(entry.LoadError, "加载失败", "确认", "重试", IsWarn:=True)
            If r = 2 Then InstallSingleFromUi(ArchivePath)
        Catch ex As Exception
            Logger.Warn(ex, "安装插件失败：" & ArchivePath)
            Dim r = MyMsgBox(ex.Message, "加载失败", "确认", "重试", IsWarn:=True)
            If r = 2 Then InstallSingleFromUi(ArchivePath)
        End Try
    End Sub

    Private Function FindPluginRoot(Dir As String) As String
        If HasPluginFiles(Dir) Then Return Dir
        Try
            For Each subFolder In Directory.GetDirectories(Dir)
                If HasPluginFiles(subFolder) Then Return subFolder
            Next
            For Each subFolder In Directory.GetDirectories(Dir)
                For Each subFolder2 In Directory.GetDirectories(subFolder)
                    If HasPluginFiles(subFolder2) Then Return subFolder2
                Next
            Next
        Catch
        End Try
        Return ""
    End Function

    Private Sub CopyDirectory(Src As String, Dst As String)
        Directory.CreateDirectory(Dst)
        For Each f In Directory.GetFiles(Src)
            File.Copy(f, Path.Combine(Dst, Path.GetFileName(f)), True)
        Next
        For Each d In Directory.GetDirectories(Src)
            CopyDirectory(d, Path.Combine(Dst, Path.GetFileName(d)))
        Next
    End Sub

    '================ 解压（zip 内置 / 7z·rar 用 7-Zip） ================

    Friend Sub ExtractZipTo(ZipPath As String, DestDir As String)
        Directory.CreateDirectory(DestDir)
        Dim fullDest = IO.Path.GetFullPath(DestDir)
        If Not fullDest.EndsWith("\") Then fullDest &= "\"
        Using zip As ZipArchive = ZipFile.OpenRead(ZipPath)
            For Each e In zip.Entries
                Dim nm = e.FullName.Replace("/", "\").TrimStart("\"c)
                If nm = "" Then Continue For
                Dim targetPath = IO.Path.GetFullPath(IO.Path.Combine(DestDir, nm))
                If Not targetPath.StartsWith(fullDest, StringComparison.OrdinalIgnoreCase) Then Continue For
                If String.IsNullOrEmpty(e.Name) Then
                    Directory.CreateDirectory(targetPath)
                Else
                    Directory.CreateDirectory(Path.GetDirectoryName(targetPath))
                    e.ExtractToFile(targetPath, True)
                End If
            Next
        End Using
    End Sub

    Friend Sub ExtractArchive(ArchivePath As String, DestDir As String)
        Directory.CreateDirectory(DestDir)
        Dim ext = Path.GetExtension(ArchivePath).ToLower()
        If ext = ".zip" Then
            Try
                ExtractZipTo(ArchivePath, DestDir)
                Return
            Catch ex As Exception
                Dim z7 = Find7z()
                If z7 = "" Then Throw New Exception("解压 zip 失败：" & ex.Message)
                Run7zExtract(z7, ArchivePath, DestDir)
                Return
            End Try
        End If
        Dim seven = Find7z()
        If seven = "" Then
            Throw New Exception("解压 " & ext & " 需要 7-Zip：请安装 7-Zip（默认路径 C:\Program Files\7-Zip\7z.exe）后重试")
        End If
        Run7zExtract(seven, ArchivePath, DestDir)
    End Sub

    Private Sub Run7zExtract(SevenZip As String, ArchivePath As String, DestDir As String)
        Dim psi As New ProcessStartInfo With {
            .FileName = SevenZip,
            .Arguments = "x -y -bd -o""" & DestDir.TrimEnd("\"c) & """ """ & ArchivePath & """",
            .UseShellExecute = False,
            .CreateNoWindow = True
        }
        Using p = Process.Start(psi)
            If Not p.WaitForExit(180000) Then
                Try
                    p.Kill()
                Catch
                End Try
                Throw New Exception("解压超时：" & Path.GetFileName(ArchivePath))
            End If
            If p.ExitCode <> 0 Then Throw New Exception("解压失败（7-Zip 退出码 " & p.ExitCode & "）：" & Path.GetFileName(ArchivePath))
        End Using
    End Sub

    Private Function Find7z() As String
        Dim candidates As New List(Of String)
        Try
            Dim pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)
            Dim pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)
            Dim local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
            If pf <> "" Then candidates.Add(Path.Combine(pf, "7-Zip\7z.exe"))
            If pf86 <> "" Then candidates.Add(Path.Combine(pf86, "7-Zip\7z.exe"))
            If local <> "" Then candidates.Add(Path.Combine(local, "Programs\7-Zip\7z.exe"))
            candidates.Add(PluginsRoot() & "7z.exe")
            candidates.Add(Paths.Base & "7z.exe")
            For Each c In candidates
                If File.Exists(c) Then Return c
            Next
            Dim pathEnv = Environment.GetEnvironmentVariable("PATH")
            If Not String.IsNullOrEmpty(pathEnv) Then
                For Each d In pathEnv.Split(";"c)
                    Dim dd = d.Trim().Trim(""""c)
                    If dd = "" Then Continue For
                    Try
                        Dim f = Path.Combine(dd, "7z.exe")
                        If File.Exists(f) Then Return f
                    Catch
                    End Try
                Next
            End If
        Catch
        End Try
        Return ""
    End Function

    '================ 插件页指令辅助 ================

    Friend Function PluginBaseDir(entry As LoadedPluginEntry) As String
        If entry.IsBuiltIn Then Return PluginDataDir(entry.Id)
        Return entry.Dir
    End Function

    ''' <summary>把插件内的相对路径解析成绝对路径，并阻止跳出插件目录。</summary>
    Friend Function ResolvePluginPath(entry As LoadedPluginEntry, RelativePath As String) As String
        Dim baseDir = Path.GetFullPath(PluginBaseDir(entry))
        If Not baseDir.EndsWith("\") Then baseDir &= "\"
        Dim rel = If(RelativePath, "").Replace("/", "\").TrimStart("\"c)
        If rel = "" Then Return baseDir.TrimEnd("\"c)
        Dim full = Path.GetFullPath(Path.Combine(baseDir, rel))
        If Not full.StartsWith(baseDir, StringComparison.OrdinalIgnoreCase) Then Throw New Exception("非法的相对路径：" & RelativePath)
        Return full
    End Function

    Private ReadOnly _pluginHttp As New Lazy(Of HttpClient)(Function()
        Dim c As New HttpClient()
        c.Timeout = TimeSpan.FromMinutes(10)
        c.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "PCLPlusPlugin/1.0")
        Return c
    End Function)

    Friend Sub HttpDownloadToFile(Url As String, LocalPath As String)
        Dim dir = Path.GetDirectoryName(LocalPath)
        If Not String.IsNullOrEmpty(dir) Then Directory.CreateDirectory(dir)
        Dim bytes = _pluginHttp.Value.GetByteArrayAsync(Url).GetAwaiter().GetResult()
        File.WriteAllBytes(LocalPath, bytes)
    End Sub

    Friend Sub ShowHint(Text As String, Green As Boolean)
        RunInUi(Sub()
                    Hint(Text, If(Green, HintType.Green, HintType.Blue))
                End Sub, False)
    End Sub

    Friend Sub Shutdown()
        If IsShutingDown Then Return
        IsShutingDown = True
        Try
            ModClash.Shutdown()
        Catch ex As Exception
            Logger.Warn(ex, "关闭 Clash 网络管家失败")
        End Try
    End Sub

    '================ 插件制作模板 ================

    Friend Function TemplateDir() As String
        Return PluginsRoot() & "插件模板\"
    End Function

    ''' <summary>生成插件制作模板（带图标、附带包示例和 README），并打包一个可直接拖入安装的 插件模板示例.zip。</summary>
    Friend Function GenerateTemplate() As String
        Dim dir = TemplateDir()
        Try
            If Directory.Exists(dir) Then Directory.Delete(dir, True)
        Catch
        End Try
        Directory.CreateDirectory(dir)
        Dim utf8 As New UTF8Encoding(True)

        File.WriteAllText(dir & "set.json", TemplateManifestJson, utf8)
        File.WriteAllText(dir & "Custom.xaml", TemplateXaml, utf8)
        File.WriteAllText(dir & "README.txt", TemplateReadmeText(), utf8)
        Directory.CreateDirectory(dir & "tools\")
        File.WriteAllText(dir & "tools\hello.bat", "@echo off" & vbCrLf & "echo Hello from PCL+ plugin bundle!" & vbCrLf & "pause" & vbCrLf, Encoding.Default)
        File.WriteAllText(dir & "tools\readme.txt", "这里是插件附带包（tools 文件夹）。可以放需要部署的工具软件、脚本或源码；在 Custom.xaml 里用 run|tools/xxx.bat、tool|tools/xxx.exe|... 或 open|tools 调用。", utf8)
        Try
            File.WriteAllBytes(dir & "tools\PluginToolDemo.exe", Convert.FromBase64String(TemplateToolDemoBase64))
        Catch ex As Exception
            Logger.Warn(ex, "生成模板演示工具失败")
        End Try

        'bundle.zip 示例（解压指令演示）
        Try
            Using fs As New FileStream(dir & "bundle.zip", FileMode.Create, FileAccess.Write)
                Using za As New ZipArchive(fs, ZipArchiveMode.Create)
                    Dim ze = za.CreateEntry("hello.txt")
                    Using sw As New StreamWriter(ze.Open(), utf8)
                        sw.Write("这是 bundle.zip 里的示例文件，用 extract|bundle.zip|tools/unzipped 就能解压出来。")
                    End Using
                End Using
            End Using
        Catch ex As Exception
            Logger.Warn(ex, "生成模板 bundle.zip 失败")
        End Try

        'icon.png 示例图标
        Try
            GenerateTemplateIcon(dir & "icon.png")
        Catch ex As Exception
            Logger.Warn(ex, "生成模板图标失败")
        End Try

        '打包成可拖入安装的示例压缩包
        Try
            Dim zipPath = PluginsRoot() & "插件模板示例.zip"
            If File.Exists(zipPath) Then File.Delete(zipPath)
            ZipFile.CreateFromDirectory(dir.TrimEnd("\"c), zipPath, CompressionLevel.Optimal, False)
        Catch ex As Exception
            Logger.Warn(ex, "打包插件模板示例失败")
        End Try
        Return dir
    End Function

    Private Sub GenerateTemplateIcon(FilePath As String)
        Try
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath))
        Catch
        End Try
        Using bmp As New System.Drawing.Bitmap(64, 64)
            Using g As System.Drawing.Graphics = System.Drawing.Graphics.FromImage(bmp)
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias
                g.Clear(System.Drawing.Color.Transparent)
                Using br As New System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(255, 44, 111, 212))
                    g.FillEllipse(br, 2, 2, 60, 60)
                End Using
                Using fnt As New System.Drawing.Font("Arial", 30, System.Drawing.FontStyle.Bold)
                    Dim sf As New System.Drawing.StringFormat With {.Alignment = System.Drawing.StringAlignment.Center, .LineAlignment = System.Drawing.StringAlignment.Center}
                    g.DrawString("P", fnt, System.Drawing.Brushes.White, New System.Drawing.RectangleF(0, 0, 64, 64), sf)
                End Using
            End Using
            bmp.Save(FilePath, System.Drawing.Imaging.ImageFormat.Png)
        End Using
    End Sub

    Private Const TemplateManifestJson As String = "{
  ""name"": ""我的插件"",
  ""description"": ""插件模板：演示插件名、插件介绍、图标、附带包，以及 Custom.xaml 支持的全部页面与功能。""
}"

    Private Const TemplateXaml As String = "<StackPanel xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation"">
  <TextBlock Text=""欢迎使用我的插件"" FontSize=""16"" FontWeight=""Bold"" Margin=""0,0,0,4""/>
  <TextBlock Text=""这个页面由 Custom.xaml 定义。每个控件的 Tag 属性就是一条功能指令，完整说明见 README.txt。"" FontSize=""12"" Opacity=""0.65"" TextWrapping=""Wrap"" Margin=""0,0,0,10""/>

  <TextBlock Text=""一、可开关的接口 / 下载地址优化（URL 重写）"" FontSize=""14"" FontWeight=""Bold"" Margin=""0,6,0,4""/>
  <CheckBox Content=""GitHub Raw 走 gh-proxy 加速"" Tag=""mirror|gh_proxy_raw|https://raw.githubusercontent.com/|https://gh-proxy.com/https://raw.githubusercontent.com/|false"" Margin=""0,2""/>
  <CheckBox Content=""GitHub 下载走 gh-proxy 加速"" Tag=""mirror|gh_proxy_github|https://github.com/|https://gh-proxy.com/https://github.com/|false"" Margin=""0,2""/>

  <TextBlock Text=""二、启动器设置开关（勾选即写入对应设置项）"" FontSize=""14"" FontWeight=""Bold"" Margin=""0,12,0,4""/>
  <CheckBox Content=""启动游戏前自动优化内存分配（LaunchArgumentRam）"" Tag=""setting|LaunchArgumentRam|true|false"" Margin=""0,2""/>

  <TextBlock Text=""三、插件自己的开关（状态保存在插件状态里）"" FontSize=""14"" FontWeight=""Bold"" Margin=""0,12,0,4""/>
  <CheckBox Content=""示例开关（仅保存状态）"" Tag=""state|demo_switch|true"" Margin=""0,2""/>

  <TextBlock Text=""四、插件附带包（本地部署工具）"" FontSize=""14"" FontWeight=""Bold"" Margin=""0,12,0,4""/>
  <TextBlock Text=""压缩包里的其它文件会原样解压到插件目录，这里是 tools 文件夹里的示例脚本和 bundle.zip。"" FontSize=""12"" Opacity=""0.65"" TextWrapping=""Wrap"" Margin=""0,0,0,6""/>
  <WrapPanel>
    <Button Content=""打开 tools 文件夹"" Tag=""open|tools"" Padding=""12,4"" Margin=""0,0,8,6"" MinHeight=""28""/>
    <Button Content=""运行 tools\hello.bat"" Tag=""run|tools/hello.bat"" Padding=""12,4"" Margin=""0,0,8,6"" MinHeight=""28""/>
    <Button Content=""解压 bundle.zip 到 tools\unzipped"" Tag=""extract|bundle.zip|tools/unzipped"" Padding=""12,4"" Margin=""0,0,8,6"" MinHeight=""28""/>
    <Button Content=""下载示例文件到 tools（联网）"" Tag=""download|https://www.example.com/|tools/example.html"" Padding=""12,4"" Margin=""0,0,8,6"" MinHeight=""28""/>
  </WrapPanel>

  <TextBlock Text=""五、Clash 网络管家指令（可选）"" FontSize=""14"" FontWeight=""Bold"" Margin=""0,12,0,4""/>
  <TextBlock Text=""内置的 Clash 网络管家插件就是用同一套 Tag 指令搭出来的：Tag=&quot;clash|vpn&quot;，以及 clash|refresh_subs、clash|apply_sub、clash|add_sub、clash|del_sub、clash|refresh_nodes、clash|select_node、clash|test_delay；配合 Name=&quot;Info&quot;、&quot;SubList&quot;、&quot;SubUrl&quot;、&quot;SubName&quot;、&quot;GroupList&quot;、&quot;NodeList&quot;、&quot;DelaySummary&quot;、&quot;DelayList&quot; 这些控件使用。"" FontSize=""12"" Opacity=""0.65"" TextWrapping=""Wrap""/>
<TextBlock Text=""六、调用插件附带工具（tool 指令）"" FontSize=""14"" FontWeight=""Bold"" Margin=""0,12,0,4""/>
  <TextBlock Text=""页面上的 TextBox / ComboBox / CheckBox / TextBlock 用 Name 命名后，可在 tool 指令里用 {控件名} 把它的值传成命令行参数；工具往标准输出打印 STATUS|文本、APPEND|文本、ITEM|显示文字|值、SELECT|值、HINT|green或red|文本，就能回写状态文字、下拉框选项、选中项和左下角提示。"" FontSize=""12"" Opacity=""0.65"" TextWrapping=""Wrap"" Margin=""0,0,0,6""/>
  <TextBox Name=""ToolInput"" Text=""你好，PCL+"" Margin=""0,2,0,4""/>
  <ComboBox Name=""ToolMode"" Width=""180"" HorizontalAlignment=""Left"" Margin=""0,2,0,4"">
    <ComboBoxItem Content=""模式 A"" Tag=""A"" IsSelected=""True""/>
    <ComboBoxItem Content=""模式 B"" Tag=""B""/>
  </ComboBox>
  <Button Content=""运行 tools\PluginToolDemo.exe"" Tag=""tool|tools/PluginToolDemo.exe|run &quot;{ToolInput}&quot; &quot;{ToolMode}&quot;|ToolStatus|ToolResult"" Padding=""12,4"" Margin=""0,4,0,4"" MinHeight=""28"" HorizontalAlignment=""Left""/>
  <ComboBox Name=""ToolResult"" Width=""280"" HorizontalAlignment=""Left"" Margin=""0,4,0,2""/>
  <TextBlock Name=""ToolStatus"" Text=""尚未运行示例工具"" FontSize=""12"" TextWrapping=""Wrap"" Opacity=""0.8""/>
</StackPanel>"

    Private Function TemplateReadmeText() As String
        Return String.Join(vbCrLf, New String() {
            "PCL+ 插件制作模板（压缩包格式）",
            "====================================",
            "",
            "一、压缩包结构（.zip / .7z / .rar 都可以，把本文件夹里的东西打包到压缩包根目录即可）：",
            "  set.json       必需（文件名必须叫 set.json）。插件说明文件（UTF-8 的 JSON），支持字段：",
            "                   name        插件名",
            "                   description 插件介绍",
            "                 （也可以叫 title / 插件名、desc / 插件介绍 / 简介）",
            "  Custom.xaml    必需（文件名必须叫 Custom.xaml）。插件页面，用标准 WPF XAML 控件（StackPanel / Grid / TextBlock / CheckBox / Button / TextBox / ComboBox / Image…）编写；",
            "                 控件用 Tag 属性声明要执行的功能（指令表见下）。",
            "  ★ set.json 和 Custom.xaml 缺一不可，少一个插件都不会被加载。",
            "  icon.png       可选。插件图标（建议 64x64 或 128x128 的 PNG）；没有这个文件时自动使用 PCL 图标。",
            "  其它文件/文件夹 可选。插件附带包：可以是需要部署的工具软件、脚本、源码等，会原样解压到插件目录。",
            "                 Custom.xaml 里用相对路径（如 tools/hello.bat）访问它们。",
            "",
            "二、安装：把压缩包（.zip / .7z / .rar）拖进 PCL+ 窗口任意位置，或在「百宝箱 → 插件管理」点「安装插件…」。",
            "  安装成功后左下角会出现绿底白字「(插件名)成功加载!」，并且在左侧边栏的「插件」分类下出现以插件名命名的页面；",
            "  失败会弹出红底「加载失败」提示框（确认 / 重试）。",
            "  .7z / .rar 需要本机安装 7-Zip（默认路径 C:\\Program Files\\7-Zip\\7z.exe）。",
            "",
            "三、Tag 指令表（写在控件的 Tag 属性里，多参数用 | 分隔）：",
            "",
            "  【CheckBox（复选框）】",
            "  mirror|规则ID|原地址前缀|替换后的前缀|默认是否开启",
            "      可开关的接口 / 下载地址优化：启动器的网络请求以「原地址前缀」开头时，自动替换成「替换后的前缀」。",
            "  setting|启动器设置键|勾选时的值|取消勾选时的值",
            "      直接读写启动器设置（例如 LaunchArgumentRam、ToolDownloadCert），勾选状态跟随设置当前值。",
            "  state|键名|默认是否开启",
            "      插件自己的开关，状态保存在 PCL\\Plugins\\state.json。",
            "  clash|vpn",
            "      开启 / 关闭 Clash 网络管家 VPN（启动 mihomo 核心并设置系统代理 127.0.0.1:17897）。",
            "",
            "  【Button（按钮）】",
            "  open|相对路径",
            "      用资源管理器打开插件目录里的文件夹（不存在会自动创建）；相对路径留空就是打开插件根目录。",
            "  run|相对路径|启动参数（可省略）",
            "      启动插件目录里的程序或脚本（.exe / .bat / .cmd / .ps1 等），工作目录为该文件所在目录 —— 用来做本地部署工具。",
            "  download|下载地址|相对保存路径",
            "      后台下载文件到插件目录里的指定位置（HTTP/HTTPS）。",
            "  extract|压缩包相对路径|解压目标相对路径",
            "      把插件目录里的 zip 解压到指定文件夹（用于解开插件附带包）。",
            "  clash|refresh_subs     刷新订阅列表（需要页面里有 Name=""SubList"" 的下拉框）",
            "  clash|apply_sub        应用所选订阅",
            "  clash|add_sub          添加自定义订阅（需要 Name=""SubUrl""、""SubName"" 的输入框）",
            "  clash|del_sub          删除所选自定义订阅",
            "  clash|refresh_nodes    刷新节点列表（需要 Name=""GroupList""、""NodeList"" 的下拉框）",
            "  clash|select_node      切换到所选节点",
            "  clash|test_delay       并发测试所有节点延迟（结果写入 Name=""DelaySummary""、""DelayList"" 的文本块）",
            "  clash 指令配合的控件 Name：Info（状态说明 TextBlock）、SubList、SubUrl、SubName、GroupList、NodeList、DelaySummary、DelayList。",
            "  tool|工具相对路径|参数模板|状态文本控件名|下拉框控件名（可省略）",
            "      运行插件目录里的 exe 工具，参数模板里用 {控件名} 读取页面控件（TextBox / ComboBox / CheckBox / TextBlock）的值；",
            "      工具的标准输出（UTF-8）支持：STATUS|文本（设置状态文本）、APPEND|文本（追加状态文本）、",
            "      ITEM|显示文字|值（向下拉框添加一项）、SELECT|值（选中下拉框对应值）、HINT|green或red|文本（左下角提示）。",
            "      示例：Tag=""tool|tools/PluginToolDemo.exe|run '{ToolInput}' '{ToolMode}'|ToolStatus|ToolResult""（参数里的引号也可以写成 &quot;）。",
            "",
            "四、打包：把 set.json、Custom.xaml、icon.png 以及附带包（tools 等）一起压缩成 .zip 即可；",
            "  也可以把整个文件夹压缩（多套一层文件夹也能识别）。",
            "  PCL\\Plugins\\插件模板示例.zip 是自动打包好的示例，可以直接拖进启动器安装试用。",
            "",
            "五、注意：插件页面由 PCL+ 在本机解析运行，插件可以执行本机程序、修改文件；请只安装你信任的插件。"
        })
    End Function

End Module