Imports System.Globalization
Imports System.IO.Compression
Imports System.Text
Imports Newtonsoft.Json.Linq

''' <summary>
''' PCL+ 个性化配置与启动器设置的导入导出。
''' </summary>
Public Class SetupTransfer

    Private Const CustomizationManifestName As String = "pclplus_customization.json"
    Private Const SettingsManifestName As String = "pclplus_settings.json"
    Private Const ExportFormatVersion As Integer = 1

    Private Shared ReadOnly PrivacyKeywords As String() = {
        "login", "account", "token", "oauth", "pass", "secret", "identify",
        "potato", "auth", "profile", "cookie", "credential", "invite"
    }
    Private Shared ReadOnly ExcludedMusicExtensions As String() = {"ini", "jpg", "txt", "cfg", "lrc", "db", "png"}

#Region "入口"

    Public Shared Sub ExportCustomization()
        Try
            Dim outDir As String = Paths.Base & "PCL\OUT\"
            Directory.CreateDirectory(outDir)
            Dim outPath As String = MakeUniqueOutPath(outDir, "PCL+个性化配置", ".zip")
            Dim settingValues = New JObject()
            Dim count As Integer = 0
            For Each entry In Settings.Entries.Values
                If Not IsCustomizationSetting(entry) Then Continue For
                Try
                    Dim value = Settings.Get(entry.Key)
                    settingValues(entry.Key) = SerializeSettingValue(value)
                    count += 1
                Catch ex As Exception
                    Logger.Warn(ex, $"导出个性化设置项失败：{entry.Key}")
                End Try
            Next

            Dim picturesFolder As String = Paths.Base & "PCL\Pictures\"
            Dim musicsFolder As String = Paths.Base & "PCL\Musics\"
            Dim logoPath As String = Paths.Base & "PCL\Logo.png"
            Dim customPath As String = Paths.Base & "PCL\Custom.xaml"
            Directory.CreateDirectory(picturesFolder)
            Directory.CreateDirectory(musicsFolder)

            Using zip = ZipFile.Open(outPath, ZipArchiveMode.Create)
                Dim manifest = New JObject From {
                    {"format", "PCL+"},
                    {"kind", "customization"},
                    {"version", ExportFormatVersion},
                    {"createdAt", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)},
                    {"settings", settingValues}
                }
                WriteJsonEntry(zip, CustomizationManifestName, manifest)
                AddDirectoryEntries(zip, picturesFolder, "PCL/Pictures/", {"ini", "db"})
                AddDirectoryEntries(zip, musicsFolder, "PCL/Musics/", ExcludedMusicExtensions)
                If File.Exists(logoPath) Then AddFileEntry(zip, logoPath, "PCL/Logo.png")
                If File.Exists(customPath) Then AddFileEntry(zip, customPath, "PCL/Custom.xaml")
            End Using

            Logger.Info($"已导出个性化配置：{outPath}（{count} 项设置）")
            Hint("个性化配置已导出！", HintType.Green, False)
            OpenExplorer(outPath)
        Catch ex As Exception
            Logger.Error(ex, "导出个性化配置失败", LogBehavior.Alert)
            Hint("导出个性化配置失败：" & ex.Message, HintType.Red)
        End Try
    End Sub

    Public Shared Sub ImportCustomization()
        Try
            Dim outDir As String = Paths.Base & "PCL\OUT\"
            Directory.CreateDirectory(outDir)
            Dim filePath = Dialogs.SelectFile("选择个性化配置压缩包", False, outDir, {({"zip"}, "个性化配置压缩包")}).FirstOrDefault()
            If String.IsNullOrEmpty(filePath) Then Return

            Dim tempDir As String = Path.Combine(PathTemp & "CustomImport_" & Guid.NewGuid().ToString("N") & "\")
            Directory.CreateDirectory(tempDir)
            Try
                Dim manifest As JObject = Nothing
                Using zip = ZipFile.OpenRead(filePath)
                    Dim manifestEntry = zip.Entries.FirstOrDefault(Function(e) Path.GetFileName(e.FullName).Equals(CustomizationManifestName, StringComparison.OrdinalIgnoreCase))
                    If manifestEntry Is Nothing Then Throw New InvalidDataException("压缩包中缺少个性化配置清单。")
                    manifest = ReadJsonEntry(manifestEntry)
                    If manifest("format")?.ToString <> "PCL+" OrElse manifest("kind")?.ToString <> "customization" Then
                        Throw New InvalidDataException("不是有效的 PCL+ 个性化配置压缩包。")
                    End If
                    For Each entry In zip.Entries
                        Dim normalized As String = entry.FullName.Replace("\", "/")
                        If normalized.EndsWith("/") Then Continue For
                        If normalized.Contains("..") OrElse normalized.StartsWith("/") Then Continue For
                        If Not (normalized.Equals(CustomizationManifestName, StringComparison.OrdinalIgnoreCase) OrElse
                                normalized.StartsWith("PCL/Pictures/", StringComparison.OrdinalIgnoreCase) OrElse
                                normalized.StartsWith("PCL/Musics/", StringComparison.OrdinalIgnoreCase) OrElse
                                normalized.Equals("PCL/Logo.png", StringComparison.OrdinalIgnoreCase) OrElse
                                normalized.Equals("PCL/Custom.xaml", StringComparison.OrdinalIgnoreCase)) Then Continue For
                        Dim dest = Path.Combine(tempDir, normalized.Replace("/", "\"))
                        Directory.CreateDirectory(Path.GetDirectoryName(dest))
                        entry.ExtractToFile(dest, True)
                    Next
                End Using

                ' 停止正在播放的背景音乐，避免占用文件
                Try
                    MusicNAudio?.Stop()
                Catch
                End Try
                MusicNAudio = Nothing
                Try
                    If FrmMain IsNot Nothing Then
                        FrmMain.ImageTitleLogo.Source = Nothing
                        FrmMain.ImgBack.Background = Nothing
                    End If
                Catch ex As Exception
                    Logger.Warn(ex, "释放背景图片与标题栏图片失败")
                End Try

                Dim picturesTarget As String = Paths.Base & "PCL\Pictures\"
                Dim musicsTarget As String = Paths.Base & "PCL\Musics\"
                ReplaceFolder(Path.Combine(tempDir, "PCL\Pictures"), picturesTarget)
                ReplaceFolder(Path.Combine(tempDir, "PCL\Musics"), musicsTarget)

                Dim logoSource As String = Path.Combine(tempDir, "PCL\Logo.png")
                Dim logoTarget As String = Paths.Base & "PCL\Logo.png"
                If File.Exists(logoSource) Then
                    File.Copy(logoSource, logoTarget, True)
                ElseIf File.Exists(logoTarget) Then
                    Try
                        File.Delete(logoTarget)
                    Catch ex As Exception
                        Logger.Warn(ex, "清理旧标题栏图片失败")
                    End Try
                End If

                Dim customSource As String = Path.Combine(tempDir, "PCL\Custom.xaml")
                Dim customTarget As String = Paths.Base & "PCL\Custom.xaml"
                If File.Exists(customSource) Then
                    File.Copy(customSource, customTarget, True)
                ElseIf File.Exists(customTarget) Then
                    Try
                        File.Delete(customTarget)
                    Catch ex As Exception
                        Logger.Warn(ex, "清理旧主页布局文件失败")
                    End Try
                End If

                Dim applied As Integer = 0
                Dim settingsObj = TryCast(manifest("settings"), JObject)
                If settingsObj IsNot Nothing Then
                    For Each prop In settingsObj.Properties
                        Dim entry As Settings.Setting = Nothing
                        If Not Settings.Entries.TryGetValue(prop.Name, entry) Then Continue For
                        If Not IsCustomizationSetting(entry) Then Continue For
                        Try
                            Dim value = DeserializeSettingValue(entry, prop.Value?.ToString)
                            Settings.Set(entry.Key, value)
                            applied += 1
                        Catch ex As Exception
                            Logger.Warn(ex, $"导入个性化设置项失败：{prop.Name}")
                        End Try
                    Next
                End If

                RefreshAfterCustomizationImport()
                Logger.Info($"已导入个性化配置：{filePath}（{applied} 项设置）")
                Hint("个性化配置已导入！", HintType.Green)
            Finally
                Try
                    Directory.Delete(tempDir, True)
                Catch
                End Try
            End Try
        Catch ex As Exception
            Logger.Error(ex, "导入个性化配置失败", LogBehavior.Alert)
            Hint("导入个性化配置失败：" & ex.Message, HintType.Red)
        End Try
    End Sub

    Public Shared Sub ExportSettings()
        Try
            Dim outDir As String = Paths.Base & "PCL\OUT\"
            Directory.CreateDirectory(outDir)
            Dim outPath As String = MakeUniqueOutPath(outDir, "PCL+启动器设置", ".zip")
            Dim settingValues = New JObject()
            Dim count As Integer = 0
            For Each entry In Settings.Entries.Values
                If Not IsExportableSetting(entry) Then Continue For
                Try
                    Dim value = Settings.Get(entry.Key)
                    settingValues(entry.Key) = SerializeSettingValue(value)
                    count += 1
                Catch ex As Exception
                    Logger.Warn(ex, $"导出设置项失败：{entry.Key}")
                End Try
            Next

            Using zip = ZipFile.Open(outPath, ZipArchiveMode.Create)
                Dim manifest = New JObject From {
                    {"format", "PCL+"},
                    {"kind", "settings"},
                    {"version", ExportFormatVersion},
                    {"createdAt", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)},
                    {"settings", settingValues}
                }
                WriteJsonEntry(zip, SettingsManifestName, manifest)
            End Using

            Logger.Info($"已导出启动器设置：{outPath}（{count} 项设置）")
            Hint("启动器设置已导出！", HintType.Green, False)
            OpenExplorer(outPath)
        Catch ex As Exception
            Logger.Error(ex, "导出启动器设置失败", LogBehavior.Alert)
            Hint("导出启动器设置失败：" & ex.Message, HintType.Red)
        End Try
    End Sub

    Public Shared Sub ImportSettings()
        Try
            Dim outDir As String = Paths.Base & "PCL\OUT\"
            Directory.CreateDirectory(outDir)
            Dim filePath = Dialogs.SelectFile("选择启动器设置压缩包", False, outDir, {({"zip"}, "启动器设置压缩包")}).FirstOrDefault()
            If String.IsNullOrEmpty(filePath) Then Return

            Dim manifest As JObject = Nothing
            Using zip = ZipFile.OpenRead(filePath)
                Dim manifestEntry = zip.Entries.FirstOrDefault(Function(e) Path.GetFileName(e.FullName).Equals(SettingsManifestName, StringComparison.OrdinalIgnoreCase))
                If manifestEntry Is Nothing Then Throw New InvalidDataException("压缩包中缺少启动器设置清单。")
                manifest = ReadJsonEntry(manifestEntry)
                If manifest("format")?.ToString <> "PCL+" OrElse manifest("kind")?.ToString <> "settings" Then
                    Throw New InvalidDataException("不是有效的 PCL+ 启动器设置压缩包。")
                End If
            End Using

            Dim applied As Integer = 0
            Dim settingsObj = TryCast(manifest("settings"), JObject)
            If settingsObj Is Nothing Then Throw New InvalidDataException("设置清单内容为空。")
            For Each prop In settingsObj.Properties
                Dim entry As Settings.Setting = Nothing
                If Not Settings.Entries.TryGetValue(prop.Name, entry) Then Continue For
                If Not IsExportableSetting(entry) Then Continue For
                Try
                    Dim value = DeserializeSettingValue(entry, prop.Value?.ToString)
                    Settings.Set(entry.Key, value)
                    applied += 1
                Catch ex As Exception
                    Logger.Warn(ex, $"导入设置项失败：{prop.Name}")
                End Try
            Next

            RefreshAfterSettingsImport()
            Logger.Info($"已导入启动器设置：{filePath}（{applied} 项设置）")
            Hint($"启动器设置已导入（{applied} 项）！", HintType.Green)
        Catch ex As Exception
            Logger.Error(ex, "导入启动器设置失败", LogBehavior.Alert)
            Hint("导入启动器设置失败：" & ex.Message, HintType.Red)
        End Try
    End Sub

#End Region

#Region "设置项筛选与类型转换"

    Private Shared Function IsCustomizationSetting(entry As Settings.Setting) As Boolean
        If entry.Source = Settings.Sources.Instance Then Return False
        If Not entry.Key.StartsWithF("Ui") Then Return False
        Dim lowKey As String = entry.Key.ToLowerInvariant()
        If lowKey.Contains("login") OrElse lowKey.Contains("token") OrElse lowKey.Contains("oauth") OrElse lowKey.Contains("account") Then Return False
        Return True
    End Function

    Private Shared Function IsExportableSetting(entry As Settings.Setting) As Boolean
        If entry.Source = Settings.Sources.Instance OrElse entry.Encrypted Then Return False
        If entry.Key.StartsWithF("Cache") Then Return False
        Dim lowKey As String = entry.Key.ToLowerInvariant()
        For Each word In PrivacyKeywords
            If lowKey.Contains(word) Then Return False
        Next
        Return True
    End Function

    Private Shared Function SerializeSettingValue(value As Object) As String
        If value Is Nothing Then Return ""
        If TypeOf value Is Boolean Then Return If(CBool(value), "True", "False")
        If TypeOf value Is Double Then Return CDbl(value).ToString("R", CultureInfo.InvariantCulture)
        If TypeOf value Is Single Then Return CSng(value).ToString("R", CultureInfo.InvariantCulture)
        Return Convert.ToString(value, CultureInfo.InvariantCulture)
    End Function

    Private Shared Function DeserializeSettingValue(entry As Settings.Setting, raw As String) As Object
        If raw Is Nothing Then raw = ""
        Dim t As Type = entry.Type
        If t Is GetType(String) Then Return raw
        If t Is GetType(Boolean) Then Return Boolean.Parse(raw)
        If t Is GetType(Integer) Then Return Integer.Parse(raw, CultureInfo.InvariantCulture)
        If t Is GetType(Long) Then Return Long.Parse(raw, CultureInfo.InvariantCulture)
        If t Is GetType(Double) Then Return Double.Parse(raw, CultureInfo.InvariantCulture)
        If t Is GetType(Single) Then Return Single.Parse(raw, CultureInfo.InvariantCulture)
        Return Convert.ChangeType(raw, t, CultureInfo.InvariantCulture)
    End Function

#End Region

#Region "文件与刷新辅助"

    Private Shared Function MakeUniqueOutPath(outDir As String, baseName As String, extension As String) As String
        Dim stamp As String = DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture)
        Dim outFile As String = Path.Combine(outDir, baseName & "_" & stamp & extension)
        Dim index As Integer = 2
        While File.Exists(outFile)
            outFile = Path.Combine(outDir, baseName & "_" & stamp & "_" & index & extension)
            index += 1
        End While
        Return outFile
    End Function

    Private Shared Sub WriteJsonEntry(zip As ZipArchive, entryName As String, content As JObject)
        Dim entry = zip.CreateEntry(entryName, CompressionLevel.Optimal)
        Using writer = New StreamWriter(entry.Open(), New UTF8Encoding(False))
            writer.Write(content.ToString(Newtonsoft.Json.Formatting.Indented))
        End Using
    End Sub

    Private Shared Function ReadJsonEntry(entry As ZipArchiveEntry) As JObject
        Using reader = New StreamReader(entry.Open(), Encoding.UTF8)
            Return JObject.Parse(reader.ReadToEnd())
        End Using
    End Function

    Private Shared Sub AddFileEntry(zip As ZipArchive, sourcePath As String, entryName As String)
        zip.CreateEntryFromFile(sourcePath, entryName, CompressionLevel.Optimal)
    End Sub

    Private Shared Sub AddDirectoryEntries(zip As ZipArchive, folder As String, entryPrefix As String, excludedExtensions As String())
        If Not Directory.Exists(folder) Then Return
        For Each filePath In Directory.GetFiles(folder, "*", SearchOption.AllDirectories)
            Dim ext As String = Path.GetExtension(filePath).TrimStart("."c).ToLowerInvariant()
            If excludedExtensions.Contains(ext) Then Continue For
            Dim relativePath As String = filePath.Substring(folder.Length).TrimStart("\"c, "/"c).Replace("\", "/")
            AddFileEntry(zip, filePath, entryPrefix & relativePath)
        Next
    End Sub

    Private Shared Sub ReplaceFolder(sourceDir As String, targetDir As String)
        If Directory.Exists(targetDir) Then
            Try
                Directory.Delete(targetDir, True)
            Catch ex As Exception
                Logger.Warn(ex, $"清理文件夹失败：{targetDir}")
            End Try
        End If
        Directory.CreateDirectory(targetDir)
        If Not Directory.Exists(sourceDir) Then Return
        CopyDirectory(sourceDir, targetDir)
    End Sub

    Private Shared Sub CopyDirectory(sourceDir As String, targetDir As String)
        Directory.CreateDirectory(targetDir)
        For Each filePath In Directory.GetFiles(sourceDir)
            File.Copy(filePath, Path.Combine(targetDir, Path.GetFileName(filePath)), True)
        Next
        For Each subDir In Directory.GetDirectories(sourceDir)
            CopyDirectory(subDir, Path.Combine(targetDir, Path.GetFileName(subDir)))
        Next
    End Sub

    Private Shared Sub RefreshAfterCustomizationImport()
        Try
            FrmMain.UpdateBackgroundAndTitleBar()
        Catch ex As Exception
            Logger.Warn(ex, "刷新标题栏失败")
        End Try
        PageSetupUI.BackgroundRefresh(False, True)
        Try
            MusicRefreshPlay(False)
        Catch ex As Exception
            Logger.Warn(ex, "刷新背景音乐失败")
        End Try
        Try
            If FrmSetupUI IsNot Nothing Then FrmSetupUI.Refresh()
        Catch ex As Exception
            Logger.Warn(ex, "刷新个性化页面失败")
        End Try
        Try
            If FrmLaunchRight IsNot Nothing Then FrmLaunchRight.ForceRefresh()
        Catch ex As Exception
            Logger.Warn(ex, "刷新主页失败")
        End Try
        Try
            PageSetupUI.HiddenRefresh()
            ThemeRefresh()
        Catch ex As Exception
            Logger.Warn(ex, "刷新主题失败")
        End Try
    End Sub

    Private Shared Sub RefreshAfterSettingsImport()
        Try
            If FrmSetupUI IsNot Nothing Then FrmSetupUI.Refresh()
            If FrmSetupSystem IsNot Nothing Then FrmSetupSystem.Reload()
            If FrmSetupLaunch IsNot Nothing Then FrmSetupLaunch.Refresh()
            If FrmSetupLink IsNot Nothing Then FrmSetupLink.Reload()
        Catch ex As Exception
            Logger.Warn(ex, "刷新设置页面失败")
        End Try
        Try
            If FrmMain IsNot Nothing Then FrmMain.UpdateBackgroundAndTitleBar()
            ThemeRefresh()
            PageSetupUI.HiddenRefresh()
            PageSetupUI.BackgroundRefresh(False, True)
        Catch ex As Exception
            Logger.Warn(ex, "应用导入设置到界面失败")
        End Try
        Try
            If FrmLaunchRight IsNot Nothing Then FrmLaunchRight.ForceRefresh()
        Catch ex As Exception
            Logger.Warn(ex, "刷新主页失败")
        End Try
    End Sub

#End Region

End Class