Imports System.IO
Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Threading.Tasks
Imports System.Windows.Controls
Imports System.Windows.Markup
Imports System.Windows.Media
Imports System.Windows.Media.Imaging
Imports System.Xml.Linq

''' <summary>
''' 通用插件功能页：左侧边栏「插件」分类下每个插件对应一个，内容由插件的 Custom.xaml 渲染，
''' 控件通过 Tag 属性声明功能指令（mirror / setting / state / clash / open / run / download / extract / tool）。
''' </summary>
Public Class PagePluginHost

    Private Const DefaultXamlNs As String = "http://schemas.microsoft.com/winfx/2006/xaml/presentation"

    Private ReadOnly _pluginId As String
    Private _entry As LoadedPluginEntry
    Private _rendered As Boolean = False
    Private ReadOnly _named As New Dictionary(Of String, FrameworkElement)

    Private _clashVpnCheck As CheckBox
    Private _clashProxies As JObject
    Private _clashSubs As List(Of ClashProfile)
    Private _refreshingUi As Boolean = False
    Private _enterHooked As Boolean = False

    Private Class PluginCheckLimit
        Public Group As String
        Public Max As Integer
        Public CounterName As String
        Public UnitText As String
        Public Message As String
        Public Items As New List(Of CheckBox)
    End Class
    Private ReadOnly _checkLimits As New Dictionary(Of String, PluginCheckLimit)(StringComparer.OrdinalIgnoreCase)

    Public Sub New(PluginId As String)
        InitializeComponent()
        _pluginId = PluginId
    End Sub

    Private Sub PagePluginHost_Loaded(sender As Object, e As RoutedEventArgs) Handles Me.Loaded
        If _rendered Then Return
        _rendered = True
        PanBack.ScrollToHome()
        Try
            RenderPlugin()
        Catch ex As Exception
            Logger.Error(ex, "渲染插件页面失败：" & _pluginId)
            ShowPageError("渲染插件页面失败：" & ex.Message)
        End Try
    End Sub

#Region "渲染 Custom.xaml"

    Private Sub ShowPageError(Message As String)
        TxtPluginError.Text = Message
        TxtPluginError.Visibility = Visibility.Visible
    End Sub

    Private Shared Function LoadIcon(Path As String) As ImageSource
        Try
            If Not String.IsNullOrEmpty(Path) AndAlso IO.File.Exists(Path) Then
                Dim bmp As New BitmapImage()
                bmp.BeginInit()
                bmp.CacheOption = BitmapCacheOption.OnLoad
                bmp.UriSource = New Uri(Path, UriKind.Absolute)
                bmp.DecodePixelWidth = 80
                bmp.EndInit()
                bmp.Freeze()
                Return bmp
            End If
        Catch
        End Try
        Try
            Return CType(New MyBitmap(PathImage & "Heads/PCL2.png"), ImageSource)
        Catch
            Return Nothing
        End Try
    End Function

    Private Sub RenderPlugin()
        _entry = ModPluginManager.PluginList.FirstOrDefault(Function(x) x.Id = _pluginId)
        If _entry Is Nothing Then
            ShowPageError("插件不存在或已被移除。")
            Return
        End If
        CardHost.Title = _entry.Name
        TxtPluginName.Text = _entry.Name
        TxtPluginDesc.Text = If(_entry.Description, "")
        TxtPluginDesc.Visibility = If(String.IsNullOrEmpty(_entry.Description), Visibility.Collapsed, Visibility.Visible)
        ImgPluginIcon.Source = LoadIcon(_entry.IconPath)

        If _entry.LoadError <> "" Then
            ShowPageError("加载失败：" & _entry.LoadError)
            Return
        End If
        If Not _entry.Enabled Then
            ShowPageError("插件已被禁用，请在「百宝箱 → 插件管理」中启用。")
            Return
        End If
        Dim xaml = _entry.XamlText
        If String.IsNullOrWhiteSpace(xaml) Then
            ShowPageError("Custom.xaml 为空，无法加载插件页面。")
            Return
        End If

        '若根元素未声明默认命名空间则自动补上，方便手写 Custom.xaml
        Try
            Dim xDoc = XDocument.Parse(xaml)
            If xDoc.Root Is Nothing Then Throw New Exception("Custom.xaml 没有根元素")
            If Not xaml.Contains("xmlns=") Then
                xDoc.Root.SetAttributeValue("xmlns", DefaultXamlNs)
            End If
            xaml = xDoc.ToString(SaveOptions.DisableFormatting)
        Catch ex As Exception
            ShowPageError("Custom.xaml 解析失败：" & ex.Message)
            Return
        End Try

        Dim root As FrameworkElement
        Try
            root = TryCast(XamlReader.Parse(xaml), FrameworkElement)
        Catch ex As Exception
            ShowPageError("Custom.xaml 加载失败：" & ex.Message)
            Return
        End Try
        If root Is Nothing Then
            ShowPageError("Custom.xaml 的根元素必须是布局控件（如 StackPanel / Grid）。")
            Return
        End If

        '收集所有控件（具名控件 + Tag 指令）
        _named.Clear()
        _checkLimits.Clear()
        Dim all As New List(Of FrameworkElement)
        CollectElements(root, all)
        For Each el In all
            If Not String.IsNullOrEmpty(el.Name) AndAlso Not _named.ContainsKey(el.Name) Then _named(el.Name) = el
        Next
        For Each el In all
            ApplyThemeColor(el)
            WireElement(el)
        Next
        For Each lim In _checkLimits.Values
            RefreshCheckLimit(lim)
        Next
        PanPluginContent.Children.Add(root)

        BindClashEvents()
        RefreshClashPage()
        If Not _enterHooked Then
            _enterHooked = True
            AddHandler Me.PageEnter, AddressOf PagePluginHost_PageEnter
        End If
    End Sub

    Private Sub CollectElements(el As FrameworkElement, list As List(Of FrameworkElement))
        list.Add(el)
        For Each childObj As Object In LogicalTreeHelper.GetChildren(el)
            Dim fe = TryCast(childObj, FrameworkElement)
            If fe IsNot Nothing Then CollectElements(fe, list)
        Next
    End Sub

    Private Sub ApplyThemeColor(el As FrameworkElement)
        Try
            If TypeOf el Is TextBlock Then
                CType(el, TextBlock).SetResourceReference(TextBlock.ForegroundProperty, "ColorBrush1")
            ElseIf TypeOf el Is CheckBox OrElse TypeOf el Is RadioButton Then
                CType(el, System.Windows.Controls.Control).SetResourceReference(Control.ForegroundProperty, "ColorBrush1")
            End If
        Catch
        End Try
    End Sub

    Private Sub WireElement(el As FrameworkElement)
        If TypeOf el Is CheckBox Then
            WireCheckBox(CType(el, CheckBox))
        ElseIf TypeOf el Is Button Then
            WireButton(CType(el, Button))
        End If
    End Sub

    Private Sub WireCheckBox(cb As CheckBox)
        Dim tag = TryCast(cb.Tag, String)
        If String.IsNullOrWhiteSpace(tag) Then Return
        Dim parts = tag.Split("|"c)
        Dim cmd = parts(0).Trim().ToLower()
        Select Case cmd
            Case "mirror"
                If parts.Length < 4 Then Return
                Dim ruleId = parts(1).Trim()
                Dim matchPrefix = parts(2)
                Dim replaceWith = parts(3)
                Dim defOn = parts.Length > 4 AndAlso parts(4).Trim().ToLower() = "true"
                ModPluginManager.RegisterMirrorRule(_pluginId, ruleId, matchPrefix, replaceWith, defOn)
                Dim rule = ModPluginManager.MirrorEntries.FirstOrDefault(Function(x) x.PluginId = _pluginId AndAlso x.Id = ruleId)
                cb.IsChecked = If(rule IsNot Nothing AndAlso ModPluginManager.IsMirrorOn(rule), True, False)
                AddHandler cb.Click, Sub(s, ev)
                                           Try
                                               Dim v As Boolean = cb.IsChecked.GetValueOrDefault()
                                               ModPluginManager.SetMirrorOn(_pluginId, ruleId, v)
                                               Hint(If(v, "已开启接口 / 下载地址优化：" & ruleId, "已关闭接口 / 下载地址优化：" & ruleId))
                                           Catch ex As Exception
                                               Hint("切换地址优化失败：" & ex.Message, HintType.Red)
                                           End Try
                                       End Sub
            Case "setting"
                If parts.Length < 4 Then Return
                Dim key = parts(1).Trim()
                Dim onVal = parts(2)
                Dim offVal = parts(3)
                cb.IsChecked = ModPluginManager.SettingValueMatches(ModPluginManager.GetLauncherSettingRaw(key), onVal)
                AddHandler cb.Click, Sub(s, ev)
                                           Try
                                               Dim v As Boolean = cb.IsChecked.GetValueOrDefault()
                                               ModPluginManager.SetLauncherSettingRaw(key, If(v, onVal, offVal))
                                               Dim label = TryCast(cb.Content, String)
                                               Hint(If(v, "已开启：", "已关闭：") & If(String.IsNullOrEmpty(label), key, label))
                                           Catch ex As Exception
                                               Hint("修改设置失败：" & ex.Message, HintType.Red)
                                           End Try
                                       End Sub
            Case "state"
                If parts.Length < 2 Then Return
                Dim key = parts(1).Trim()
                Dim defOn = parts.Length > 2 AndAlso parts(2).Trim().ToLower() = "true"
                cb.IsChecked = ModPluginManager.GetToggleValue(_pluginId, key, defOn)
                AddHandler cb.Click, Sub(s, ev)
                                           Try
                                               ModPluginManager.SetToggleValue(_pluginId, key, cb.IsChecked.GetValueOrDefault())
                                           Catch ex As Exception
                                               Hint("保存开关失败：" & ex.Message, HintType.Red)
                                           End Try
                                       End Sub
            Case "clash"
                If parts.Length >= 2 AndAlso parts(1).Trim().ToLower() = "vpn" Then
                    _clashVpnCheck = cb
                    AddHandler cb.Click, AddressOf ClashVpnCheck_Click
                End If
            Case "limit"
                ' limit|分组|最多可选数|计数文本控件名|单位|超限提示
                If parts.Length < 6 Then Return
                Dim grp = parts(1).Trim()
                Dim maxN As Integer
                If Not Integer.TryParse(parts(2).Trim(), maxN) OrElse maxN <= 0 Then Return
                Dim counterName = parts(3).Trim()
                Dim unitText = parts(4).Trim()
                Dim limitMsg = parts(5).Trim()
                Dim lim As PluginCheckLimit = Nothing
                If Not _checkLimits.TryGetValue(grp, lim) Then
                    lim = New PluginCheckLimit With {.Group = grp, .Max = maxN, .CounterName = counterName, .UnitText = unitText, .Message = limitMsg}
                    _checkLimits(grp) = lim
                End If
                lim.Items.Add(cb)
                AddHandler cb.Click, Sub(s, ev)
                                           Try
                                               Dim checkedCount = lim.Items.Where(Function(x) x.IsChecked.GetValueOrDefault()).Count()
                                               If cb.IsChecked.GetValueOrDefault() AndAlso checkedCount > lim.Max Then
                                                   cb.IsChecked = False
                                                   Hint(If(String.IsNullOrEmpty(lim.Message), "最多只能选择 " & lim.Max & " 项", lim.Message), HintType.Red)
                                               End If
                                               RefreshCheckLimit(lim)
                                           Catch ex As Exception
                                               Logger.Warn("处理选择数量上限失败")
                                           End Try
                                       End Sub
        End Select
    End Sub

    Private Sub RefreshCheckLimit(lim As PluginCheckLimit)
        Dim counter = Ctl(Of TextBlock)(lim.CounterName)
        If counter Is Nothing Then Return
        Dim picked As New List(Of String)
        For Each chk In lim.Items
            If chk.IsChecked.GetValueOrDefault() Then
                Dim label = Convert.ToString(chk.Content)
                If Not String.IsNullOrEmpty(label) Then picked.Add(label)
            End If
        Next
        Dim head = "已选 " & picked.Count & " / " & lim.Max & " " & lim.UnitText
        If picked.Count > 0 Then
            counter.Text = head & "：" & String.Join("、", picked)
        Else
            counter.Text = head
        End If
    End Sub

    Private Sub WireButton(btn As Button)
        Dim tag = TryCast(btn.Tag, String)
        If String.IsNullOrWhiteSpace(tag) Then Return
        Dim parts = tag.Split("|"c)
        Dim cmd = parts(0).Trim().ToLower()
        Select Case cmd
            Case "open"
                Dim rel = If(parts.Length >= 2, parts(1).Trim(), "")
                AddHandler btn.Click, Sub(s, ev)
                                           Try
                                               Dim target = ModPluginManager.ResolvePluginPath(_entry, rel)
                                               If String.IsNullOrEmpty(IO.Path.GetExtension(target)) OrElse Directory.Exists(target) Then
                                                   Directory.CreateDirectory(target)
                                                   Process.Start("explorer.exe", """" & target.TrimEnd("\"c) & """")
                                               ElseIf IO.File.Exists(target) Then
                                                   Process.Start(New ProcessStartInfo(target) With {.UseShellExecute = True})
                                               Else
                                                   Hint("路径不存在：" & rel, HintType.Red)
                                               End If
                                           Catch ex As Exception
                                               Hint("打开失败：" & ex.Message, HintType.Red)
                                           End Try
                                       End Sub
            Case "run"
                If parts.Length < 2 Then Return
                Dim rel = parts(1).Trim()
                Dim args = If(parts.Length >= 3, parts(2).Trim(), "")
                AddHandler btn.Click, Sub(s, ev)
                                           Try
                                               Dim target = ModPluginManager.ResolvePluginPath(_entry, rel)
                                               If Not IO.File.Exists(target) Then
                                                   Hint("找不到要运行的文件：" & rel, HintType.Red)
                                                   Return
                                               End If
                                               Dim wd = IO.Path.GetDirectoryName(target)
                                               Dim ext = IO.Path.GetExtension(target).ToLower()
                                               Dim psi As New ProcessStartInfo With {.WorkingDirectory = wd, .UseShellExecute = True}
                                               If ext = ".ps1" Then
                                                   psi.FileName = "powershell.exe"
                                                   psi.Arguments = "-NoProfile -ExecutionPolicy Bypass -File """ & target & """ " & args
                                               Else
                                                   psi.FileName = target
                                                   psi.Arguments = args
                                               End If
                                               Process.Start(psi)
                                               Hint("已运行：" & IO.Path.GetFileName(target))
                                           Catch ex As Exception
                                               Hint("运行失败：" & ex.Message, HintType.Red)
                                           End Try
                                       End Sub
            Case "download"
                If parts.Length < 3 Then
                    Hint("download 指令格式：download|下载地址|相对保存路径", HintType.Red)
                    Return
                End If
                Dim url = parts(1).Trim()
                Dim rel = parts(2).Trim()
                AddHandler btn.Click, Sub(s, ev)
                                           btn.IsEnabled = False
                                           Hint("开始下载：" & rel)
                                           Task.Run(Sub()
                                                        Try
                                                            Dim target = ModPluginManager.ResolvePluginPath(_entry, rel)
                                                            ModPluginManager.HttpDownloadToFile(url, target)
                                                            RunInUi(Sub()
                                                                        btn.IsEnabled = True
                                                                        Hint("下载完成：" & rel, HintType.Green)
                                                                    End Sub)
                                                        Catch ex As Exception
                                                            RunInUi(Sub()
                                                                        btn.IsEnabled = True
                                                                        Hint("下载失败：" & ex.Message, HintType.Red)
                                                                    End Sub)
                                                        End Try
                                                    End Sub)
                                       End Sub
            Case "extract"
                If parts.Length < 3 Then
                    Hint("extract 指令格式：extract|压缩包相对路径|解压目标相对路径", HintType.Red)
                    Return
                End If
                Dim archiveRel = parts(1).Trim()
                Dim destRel = parts(2).Trim()
                AddHandler btn.Click, Sub(s, ev)
                                           btn.IsEnabled = False
                                           Hint("开始解压：" & archiveRel)
                                           Task.Run(Sub()
                                                        Try
                                                            Dim src = ModPluginManager.ResolvePluginPath(_entry, archiveRel)
                                                            Dim dst = ModPluginManager.ResolvePluginPath(_entry, destRel)
                                                            ModPluginManager.ExtractArchive(src, dst)
                                                            RunInUi(Sub()
                                                                        btn.IsEnabled = True
                                                                        Hint("解压完成：" & destRel, HintType.Green)
                                                                    End Sub)
                                                        Catch ex As Exception
                                                            RunInUi(Sub()
                                                                        btn.IsEnabled = True
                                                                        Hint("解压失败：" & ex.Message, HintType.Red)
                                                                    End Sub)
                                                        End Try
                                                    End Sub)
                                       End Sub
            Case "clash"
                Dim subCmd = If(parts.Length >= 2, parts(1).Trim().ToLower(), "")
                AddHandler btn.Click, Sub(s, ev) HandleClashButtonClick(subCmd)
            Case "tool"
                If parts.Length < 4 Then
                    AddHandler btn.Click, Sub(s, ev) Hint("tool 指令格式：tool|工具相对路径|参数模板|状态文本控件名|下拉框控件名（可省略）", HintType.Red)
                    Return
                End If
                Dim exeRel = parts(1).Trim()
                Dim argTemplate = parts(2)
                Dim statusName = parts(3).Trim()
                Dim comboName = If(parts.Length >= 5, parts(4).Trim(), "")
                Dim imageName = If(parts.Length >= 6, parts(5).Trim(), "")
                AddHandler btn.Click, Sub(s, ev) RunPluginTool(btn, exeRel, argTemplate, statusName, comboName, imageName)
        End Select
    End Sub

    '================ 插件工具指令（tool） ================

    ''' <summary>
    ''' 运行插件目录里的工具程序，并把命名控件（TextBox / ComboBox / CheckBox）的值通过 {控件名} 传入参数。
    ''' 工具的标准输出协议（每行一条，UTF-8）：
    '''   STATUS|文本        设置状态文本控件内容
    '''   APPEND|文本        追加状态文本
    '''   ITEM|显示文字|值   向下拉框添加一项（值写入 ComboBoxItem.Tag）
    '''   SELECT|值          选中下拉框中对应值的项
    '''   HINT|green/red|文本 左下角提示
    '''   IMAGE|图片路径     显示到 tool 指令第 6 个参数指定的 Image 控件
    ''' </summary>
    Private Sub RunPluginTool(btn As Button, ExeRel As String, ArgTemplate As String, StatusName As String, ComboName As String, Optional ImageName As String = "")
        Dim target As String
        Try
            target = ModPluginManager.ResolvePluginPath(_entry, ExeRel)
        Catch ex As Exception
            Hint("找不到插件工具：" & ExeRel, HintType.Red)
            Return
        End Try
        If Not IO.File.Exists(target) Then
            Hint("找不到插件工具：" & ExeRel, HintType.Red)
            Return
        End If
        Dim comboBox As ComboBox = If(String.IsNullOrEmpty(ComboName), Nothing, Ctl(Of ComboBox)(ComboName))
        Dim statusBox As TextBlock = If(String.IsNullOrEmpty(StatusName), Nothing, Ctl(Of TextBlock)(StatusName))
        Dim imageBox As Image = If(String.IsNullOrEmpty(ImageName), Nothing, Ctl(Of Image)(ImageName))
        Dim args As String
        Try
            args = BuildToolArguments(ArgTemplate)
        Catch ex As Exception
            Hint("工具参数错误：" & ex.Message, HintType.Red)
            Return
        End Try
        If comboBox IsNot Nothing Then comboBox.Items.Clear()
        If statusBox IsNot Nothing Then statusBox.Text = "正在处理，请稍候…"
        btn.IsEnabled = False
        Dim wd = IO.Path.GetDirectoryName(target)
        Task.Run(Sub()
                     Dim hadHint As Boolean = False
                     Dim errSb As New StringBuilder()
                     Try
                         Dim psi As New ProcessStartInfo With {
                             .FileName = target,
                             .Arguments = args,
                             .WorkingDirectory = wd,
                             .UseShellExecute = False,
                             .CreateNoWindow = True,
                             .RedirectStandardOutput = True,
                             .RedirectStandardError = True,
                             .StandardOutputEncoding = Encoding.UTF8,
                             .StandardErrorEncoding = Encoding.UTF8
                         }
                         Using p As Process = Process.Start(psi)
                             Dim errTask = Task.Run(Sub()
                                                        Try
                                                            Do While True
                                                                Dim eline = p.StandardError.ReadLine()
                                                                If eline Is Nothing Then Exit Do
                                                                errSb.AppendLine(eline)
                                                            Loop
                                                        Catch
                                                        End Try
                                                    End Sub)
                             Dim oline As String
                             Do While True
                                 oline = p.StandardOutput.ReadLine()
                                 If oline Is Nothing Then Exit Do
                                 Dim t = oline.TrimEnd()
                                 If t.StartsWith("STATUS|") Then
                                     Dim txt = t.Substring(7)
                                     RunInUi(Sub()
                                                 If statusBox IsNot Nothing Then statusBox.Text = txt
                                             End Sub)
                                 ElseIf t.StartsWith("APPEND|") Then
                                     Dim txt = t.Substring(7)
                                     RunInUi(Sub()
                                                 If statusBox IsNot Nothing Then
                                                     statusBox.Text = If(String.IsNullOrEmpty(statusBox.Text), txt, statusBox.Text & vbCrLf & txt)
                                                 End If
                                             End Sub)
                                 ElseIf t.StartsWith("ITEM|") Then
                                     Dim ip = t.Split(New Char() {"|"c}, 3)
                                     If ip.Length >= 3 AndAlso comboBox IsNot Nothing Then
                                         Dim lbl = ip(1)
                                         Dim val = ip(2)
                                         RunInUi(Sub()
                                                     comboBox.Items.Add(New ComboBoxItem With {.Content = lbl, .Tag = val})
                                                 End Sub)
                                     End If
                                 ElseIf t.StartsWith("SELECT|") Then
                                     Dim val = t.Substring(7)
                                     RunInUi(Sub()
                                                 If comboBox Is Nothing Then Return
                                                 For i = 0 To comboBox.Items.Count - 1
                                                     Dim ci = TryCast(comboBox.Items(i), ComboBoxItem)
                                                     If ci IsNot Nothing AndAlso Convert.ToString(ci.Tag) = val Then
                                                         comboBox.SelectedIndex = i
                                                         Exit For
                                                     End If
                                                 Next
                                                 If comboBox.SelectedIndex < 0 AndAlso comboBox.Items.Count > 0 Then comboBox.SelectedIndex = 0
                                             End Sub)
                                 ElseIf t.StartsWith("SET|") Then
                                    ' SET|控件名|值：回写页面控件（TextBox / TextBlock）
                                    Dim sp = t.Split(New Char() {"|"c}, 3)
                                    If sp.Length >= 3 Then
                                        Dim targetName = sp(1).Trim()
                                        Dim val = sp(2)
                                        RunInUi(Sub()
                                                    Dim tb0 = Ctl(Of TextBox)(targetName)
                                                    If tb0 IsNot Nothing Then
                                                        tb0.Text = val
                                                        Return
                                                    End If
                                                    Dim txt0 = Ctl(Of TextBlock)(targetName)
                                                    If txt0 IsNot Nothing Then txt0.Text = val
                                                End Sub)
                                    End If
                                ElseIf t.StartsWith("HINT|") Then
                                     Dim hp = t.Split(New Char() {"|"c}, 3)
                                     If hp.Length >= 3 Then
                                         hadHint = True
                                         Dim htype = If(hp(1).Trim().ToLower() = "red", HintType.Red, HintType.Green)
                                         Dim htxt = hp(2)
                                         RunInUi(Sub() Hint(htxt, htype))
                                     End If
                                 ElseIf t.StartsWith("IMAGE|") Then
                                     Dim imgPath = t.Substring(6).Trim()
                                     RunInUi(Sub()
                                                 If imageBox IsNot Nothing Then ApplyToolImage(imageBox, imgPath)
                                             End Sub)
                                 ElseIf t.StartsWith("LOG|") Then
                                     Logger.Warn("插件工具 " & _pluginId & "：" & t.Substring(4))
                                 End If
                             Loop
                             p.WaitForExit()
                             Try
                                 errTask.Wait(1500)
                             Catch
                             End Try
                             Dim exitCode = p.ExitCode
                             Dim errText = errSb.ToString().Trim()
                             If exitCode <> 0 AndAlso Not hadHint Then
                                 If errText <> "" Then Logger.Warn("插件工具失败：" & _pluginId & "：" & errText)
                                 RunInUi(Sub()
                                             If errText <> "" Then
                                                 Hint("运行失败：" & errText.Split(ControlChars.Lf)(0).Trim(), HintType.Red)
                                                 If statusBox IsNot Nothing AndAlso (statusBox.Text = "" OrElse statusBox.Text = "正在处理，请稍候…") Then
                                                     statusBox.Text = "运行失败：" & errText.Split(ControlChars.Lf)(0).Trim()
                                                 End If
                                             Else
                                                 Hint("运行失败（退出码 " & exitCode & "）", HintType.Red)
                                             End If
                                         End Sub)
                             ElseIf exitCode <> 0 AndAlso errText <> "" Then
                                 Logger.Warn("插件工具 " & _pluginId & " 退出码 " & exitCode & "：" & errText)
                             End If
                             RunInUi(Sub()
                                         btn.IsEnabled = True
                                         If comboBox IsNot Nothing AndAlso comboBox.Items.Count > 0 AndAlso comboBox.SelectedIndex < 0 Then comboBox.SelectedIndex = 0
                                     End Sub)
                         End Using
                     Catch ex As Exception
                         Logger.Error(ex, "运行插件工具失败：" & _pluginId)
                         RunInUi(Sub()
                                     btn.IsEnabled = True
                                     Hint("运行工具失败：" & ex.Message, HintType.Red)
                                 End Sub)
                     End Try
                 End Sub)
    End Sub

    Private Sub ApplyToolImage(imageBox As Image, FilePath As String)
        Try
            If String.IsNullOrEmpty(FilePath) OrElse Not IO.File.Exists(FilePath) Then Return
            Dim bmp As New BitmapImage()
            bmp.BeginInit()
            bmp.CacheOption = BitmapCacheOption.OnLoad
            bmp.UriSource = New Uri(FilePath, UriKind.Absolute)
            bmp.DecodePixelWidth = 1280
            bmp.EndInit()
            bmp.Freeze()
            imageBox.Source = bmp
        Catch ex As Exception
            Logger.Warn("加载插件工具输出图片失败：" & FilePath)
        End Try
    End Sub

    Private Function GetToolControlValue(Name As String) As String
        Dim el As FrameworkElement = Nothing
        If Not _named.TryGetValue(Name, el) OrElse el Is Nothing Then Return ""
        Dim tb = TryCast(el, TextBox)
        If tb IsNot Nothing Then Return tb.Text
        Dim cb = TryCast(el, ComboBox)
        If cb IsNot Nothing Then
            Dim ci = TryCast(cb.SelectedItem, ComboBoxItem)
            If ci IsNot Nothing Then Return Convert.ToString(ci.Tag)
            If cb.SelectedItem IsNot Nothing Then Return cb.SelectedItem.ToString()
            Return ""
        End If
        Dim chk = TryCast(el, CheckBox)
        If chk IsNot Nothing Then Return If(chk.IsChecked.GetValueOrDefault(), "true", "false")
        Dim txt = TryCast(el, TextBlock)
        If txt IsNot Nothing Then Return txt.Text
        Return ""
    End Function

    Private Function ExpandToolPlaceholders(Value As String) As String
        Return Regex.Replace(Value, "\{([A-Za-z0-9_]+)\}", Function(m) GetToolControlValue(m.Groups(1).Value))
    End Function

    Private Function BuildToolArguments(Template As String) As String
        Dim tokens As New List(Of String)
        Dim cur As New StringBuilder()
        Dim quote As Char = ControlChars.NullChar
        Dim hasToken As Boolean = False
        Dim i = 0
        While i < Template.Length
            Dim c = Template(i)
            If quote <> ControlChars.NullChar Then
                If c = quote Then
                    quote = ControlChars.NullChar
                Else
                    cur.Append(c)
                End If
                hasToken = True
            ElseIf c = """"c OrElse c = "'"c Then
                quote = c
                hasToken = True
            ElseIf Char.IsWhiteSpace(c) Then
                If hasToken Then
                    tokens.Add(cur.ToString())
                    cur.Clear()
                    hasToken = False
                End If
            Else
                cur.Append(c)
                hasToken = True
            End If
            i += 1
        End While
        If quote <> ControlChars.NullChar Then Throw New Exception("参数模板里的引号没有闭合")
        If hasToken Then tokens.Add(cur.ToString())
        Dim sb As New StringBuilder()
        For Each tk In tokens
            Dim expanded = ExpandToolPlaceholders(tk)
            If sb.Length > 0 Then sb.Append(" "c)
            sb.Append(QuoteToolArgument(expanded))
        Next
        Return sb.ToString()
    End Function

    Private Shared Function QuoteToolArgument(s As String) As String
        If s Is Nothing Then s = ""
        If s.Length > 0 AndAlso Not s.Any(Function(c) Char.IsWhiteSpace(c) OrElse c = """"c) Then Return s
        Dim sb As New StringBuilder()
        sb.Append(""""c)
        Dim bs = 0
        For Each c In s
            If c = "\"c Then
                bs += 1
            ElseIf c = """"c Then
                sb.Append("\"c, bs * 2 + 1)
                sb.Append(""""c)
                bs = 0
            Else
                If bs > 0 Then sb.Append("\"c, bs)
                bs = 0
                sb.Append(c)
            End If
        Next
        If bs > 0 Then sb.Append("\"c, bs * 2)
        sb.Append(""""c)
        Return sb.ToString()
    End Function

#End Region

#Region "Clash 网络管家指令"

    Private Sub PagePluginHost_PageEnter()
        Try
            RefreshClashPage()
        Catch ex As Exception
            Logger.Warn(ex, "刷新插件页面失败")
        End Try
    End Sub

    Private Function Ctl(Of T As FrameworkElement)(Name As String) As T
        Dim el As FrameworkElement = Nothing
        If _named.TryGetValue(Name, el) Then Return TryCast(el, T)
        Return Nothing
    End Function

    Private Sub BindClashEvents()
        Dim groupBox = Ctl(Of ComboBox)("GroupList")
        If groupBox IsNot Nothing Then AddHandler groupBox.SelectionChanged, AddressOf ClashGroup_SelectionChanged
    End Sub

    Private Sub ClashGroup_SelectionChanged(sender As Object, e As SelectionChangedEventArgs)
        If _refreshingUi Then Return
        Try
            FillClashNodes()
        Catch ex As Exception
            Logger.Warn(ex, "切换节点分组失败")
        End Try
    End Sub

    Private Sub ClashVpnCheck_Click(sender As Object, e As RoutedEventArgs)
        If _refreshingUi OrElse _clashVpnCheck Is Nothing Then Return
        If _clashVpnCheck.IsChecked.GetValueOrDefault() Then
            Try
                ModClash.Start()
                Hint("VPN 已开启（系统代理 → 127.0.0.1:" & ModClash.CorePort & "）", HintType.Green)
            Catch ex As Exception
                Logger.Warn(ex, "开启 VPN 失败")
                MyMsgBox("开启 VPN 失败：" & ex.Message, "VPN 开启失败", "知道了", IsWarn:=True)
            End Try
        Else
            Try
                ModClash.[Stop]()
                Hint("VPN 已关闭，系统代理已恢复")
            Catch ex As Exception
                Logger.Warn(ex, "关闭 VPN 失败")
            End Try
        End If
        RunInUi(Sub() RefreshClashPage())
    End Sub

    Private Sub RefreshClashPage()
        Dim infoTb = Ctl(Of TextBlock)("Info")
        Dim subListBox = Ctl(Of ComboBox)("SubList")
        Dim groupBox = Ctl(Of ComboBox)("GroupList")
        Dim hasClash = infoTb IsNot Nothing OrElse subListBox IsNot Nothing OrElse groupBox IsNot Nothing OrElse _clashVpnCheck IsNot Nothing
        If Not hasClash Then Return

        If _clashVpnCheck IsNot Nothing Then
            _refreshingUi = True
            Try
                If Not ModClash.IsAvailable() Then
                    _clashVpnCheck.IsEnabled = False
                    _clashVpnCheck.IsChecked = False
                Else
                    _clashVpnCheck.IsEnabled = True
                    _clashVpnCheck.IsChecked = ModClash.IsRunning()
                End If
            Finally
                _refreshingUi = False
            End Try
        End If
        RefreshClashInfoText()
        RefreshClashSubList()
        If ModClash.IsRunning() Then
            Try
                LoadClashNodes(False)
            Catch ex As Exception
                Logger.Warn(ex, "读取 Clash 节点失败")
            End Try
        End If
    End Sub

    Private Sub RefreshClashInfoText()
        Dim infoTb = Ctl(Of TextBlock)("Info")
        If infoTb Is Nothing Then Return
        If Not ModClash.IsAvailable() Then
            infoTb.Text = "没有找到 Clash Verge 的 mihomo 核心（verge-mihomo.exe），VPN 功能不可用；仍可在下面查看/添加订阅。"
            Return
        End If
        Dim prof = ModClash.CurrentProfile()
        infoTb.Text = "核心：" & ModClash.FindCore() & vbCrLf &
            "当前订阅：" & If(prof Is Nothing, "（无）", prof.Name & "（" & If(prof.FromVerge, "来自 Clash Verge", "自定义") & "）") & vbCrLf &
            "VPN 状态：" & If(ModClash.IsRunning(), "已开启（系统代理 → 127.0.0.1:" & ModClash.CorePort & "）", "已关闭")
    End Sub

    Private Sub RefreshClashSubList()
        Dim subListBox = Ctl(Of ComboBox)("SubList")
        If subListBox Is Nothing Then Return
        _clashSubs = ModClash.ListProfiles()
        _refreshingUi = True
        Try
            subListBox.Items.Clear()
            Dim activeUid = ModClash.GetActiveUid()
            Dim selIdx = -1
            For i = 0 To _clashSubs.Count - 1
                Dim p = _clashSubs(i)
                subListBox.Items.Add(p.Name & If(p.FromVerge, "（Clash Verge）", "（自定义）"))
                If p.Uid = activeUid Then selIdx = i
            Next
            If selIdx >= 0 Then
                subListBox.SelectedIndex = selIdx
            ElseIf subListBox.Items.Count > 0 Then
                subListBox.SelectedIndex = 0
            End If
        Finally
            _refreshingUi = False
        End Try
    End Sub

    Private Function SelectedClashProfile() As ClashProfile
        Dim subListBox = Ctl(Of ComboBox)("SubList")
        If subListBox Is Nothing OrElse _clashSubs Is Nothing Then Return Nothing
        Dim idx = subListBox.SelectedIndex
        If idx < 0 OrElse idx >= _clashSubs.Count Then Return Nothing
        Return _clashSubs(idx)
    End Function

    Private Sub HandleClashButtonClick(cmd As String)
        Try
            Select Case cmd
                Case "refresh_subs"
                    RefreshClashSubList()
                    RefreshClashInfoText()
                Case "apply_sub"
                    ApplyClashSub()
                Case "add_sub"
                    AddClashSub()
                Case "del_sub"
                    DelClashSub()
                Case "refresh_nodes"
                    LoadClashNodes(True)
                Case "select_node"
                    SelectClashNode()
                Case "test_delay"
                    TestClashDelay()
                Case Else
                    Hint("未知的 clash 指令：" & cmd, HintType.Red)
            End Select
        Catch ex As Exception
            Logger.Warn(ex, "执行 Clash 指令失败：" & cmd)
            Hint("执行失败：" & ex.Message, HintType.Red)
        End Try
    End Sub

    Private Sub ApplyClashSub()
        Dim prof = SelectedClashProfile()
        If prof Is Nothing Then
            Hint("请先在下拉框里选择订阅", HintType.Red)
            Return
        End If
        Dim wasRunning = ModClash.IsRunning()
        Try
            If wasRunning Then ModClash.[Stop]()
            ModClash.SetActiveUid(prof.Uid)
            If wasRunning Then ModClash.Start()
            Hint("已切换到订阅：" & prof.Name, HintType.Green)
        Catch ex As Exception
            Logger.Warn(ex, "切换订阅失败")
            MyMsgBox("切换订阅失败：" & ex.Message, "Clash 网络管家", "知道了", IsWarn:=True)
        End Try
        RefreshClashPage()
    End Sub

    Private Sub AddClashSub()
        Dim urlBox = Ctl(Of TextBox)("SubUrl")
        Dim nameBox = Ctl(Of TextBox)("SubName")
        Dim url = If(urlBox Is Nothing, "", urlBox.Text.Trim())
        Dim subName = If(nameBox Is Nothing, "", nameBox.Text.Trim())
        If url = "" Then
            Hint("请先填写订阅地址", HintType.Red)
            Return
        End If
        Dim infoTb = Ctl(Of TextBlock)("Info")
        If infoTb IsNot Nothing Then infoTb.Text = "正在下载订阅配置…"
        Task.Run(Sub()
                     Try
                         Dim prof = ModClash.AddSubscription(subName, url)
                         ModClash.SetActiveUid(prof.Uid)
                         RunInUi(Sub()
                                     If urlBox IsNot Nothing Then urlBox.Text = ""
                                     If nameBox IsNot Nothing Then nameBox.Text = ""
                                     Hint("已添加订阅：" & prof.Name, HintType.Green)
                                     RefreshClashSubList()
                                     RefreshClashInfoText()
                                 End Sub)
                     Catch ex As Exception
                         RunInUi(Sub()
                                     Hint("添加订阅失败：" & ex.Message, HintType.Red)
                                     RefreshClashInfoText()
                                 End Sub)
                     End Try
                 End Sub)
    End Sub

    Private Sub DelClashSub()
        Dim prof = SelectedClashProfile()
        If prof Is Nothing Then
            Hint("请先在下拉框里选择订阅", HintType.Red)
            Return
        End If
        If prof.FromVerge Then
            Hint("这是 Clash Verge 自己的订阅，请在 Clash Verge 里删除", HintType.Red)
            Return
        End If
        If MyMsgBox($"确定删除自定义订阅「{prof.Name}」吗？", "删除订阅", "删除", "取消") <> 1 Then Return
        Try
            ModClash.RemoveCustomSubscription(prof.Uid)
            RefreshClashPage()
            Hint("已删除订阅：" & prof.Name)
        Catch ex As Exception
            Logger.Warn(ex, "删除订阅失败")
            Hint("删除订阅失败：" & ex.Message, HintType.Red)
        End Try
    End Sub

    Private Sub LoadClashNodes(ShowMessages As Boolean)
        Dim groupBox = Ctl(Of ComboBox)("GroupList")
        If groupBox Is Nothing Then
            If ShowMessages Then Hint("插件页面里没有 Name=""GroupList"" 的分组下拉框", HintType.Red)
            Return
        End If
        If Not ModClash.IsRunning() Then
            If ShowMessages Then Hint("请先开启 VPN 再刷新节点列表", HintType.Red)
            Return
        End If
        Try
            _clashProxies = ModClash.GetProxies()
            Dim groups = ModClash.GetGroups(_clashProxies)
            Dim lastGroup = TryCast(groupBox.SelectedItem, String)
            _refreshingUi = True
            Try
                groupBox.Items.Clear()
                For Each g In groups
                    groupBox.Items.Add(g)
                Next
                If lastGroup IsNot Nothing AndAlso groups.Contains(lastGroup) Then
                    groupBox.SelectedItem = lastGroup
                ElseIf groups.Count > 0 Then
                    groupBox.SelectedIndex = 0
                End If
            Finally
                _refreshingUi = False
            End Try
            FillClashNodes()
        Catch ex As Exception
            Logger.Warn(ex, "读取 Clash 节点失败")
            If ShowMessages Then Hint("读取节点失败：" & ex.Message, HintType.Red)
        End Try
    End Sub

    Private Sub FillClashNodes()
        Dim groupBox = Ctl(Of ComboBox)("GroupList")
        Dim nodeBox = Ctl(Of ComboBox)("NodeList")
        If nodeBox Is Nothing OrElse groupBox Is Nothing Then Return
        Dim summaryTb = Ctl(Of TextBlock)("DelaySummary")
        _refreshingUi = True
        Try
            nodeBox.Items.Clear()
            Dim group = TryCast(groupBox.SelectedItem, String)
            If String.IsNullOrEmpty(group) OrElse _clashProxies Is Nothing Then
                If summaryTb IsNot Nothing Then summaryTb.Text = ""
                Return
            End If
            Dim nodes = ModClash.GetGroupNodes(_clashProxies, group)
            For Each n In nodes
                nodeBox.Items.Add(n)
            Next
            Dim cur = ModClash.GetSelectedNode(_clashProxies, group)
            If Not String.IsNullOrEmpty(cur) AndAlso nodes.Contains(cur) Then nodeBox.SelectedItem = cur
            If summaryTb IsNot Nothing Then summaryTb.Text = $"分组「{group}」：{nodes.Count} 个节点，当前：{cur}"
        Finally
            _refreshingUi = False
        End Try
    End Sub

    Private Sub SelectClashNode()
        If Not ModClash.IsRunning() Then
            Hint("请先开启 VPN", HintType.Red)
            Return
        End If
        Dim groupBox = Ctl(Of ComboBox)("GroupList")
        Dim nodeBox = Ctl(Of ComboBox)("NodeList")
        Dim group = If(groupBox Is Nothing, Nothing, TryCast(groupBox.SelectedItem, String))
        Dim node = If(nodeBox Is Nothing, Nothing, TryCast(nodeBox.SelectedItem, String))
        If String.IsNullOrEmpty(group) OrElse String.IsNullOrEmpty(node) Then
            Hint("请先选择分组和节点", HintType.Red)
            Return
        End If
        Try
            ModClash.SelectNode(group, node)
            Hint($"已切换节点：{node}", HintType.Green)
            LoadClashNodes(False)
        Catch ex As Exception
            Logger.Warn(ex, "切换节点失败")
            MyMsgBox("切换节点失败：" & ex.Message, "Clash 网络管家", "知道了", IsWarn:=True)
        End Try
    End Sub

    Private Sub TestClashDelay()
        If Not ModClash.IsRunning() Then
            Hint("请先开启 VPN 再测试节点延迟", HintType.Red)
            Return
        End If
        Dim groupBox = Ctl(Of ComboBox)("GroupList")
        Dim summaryTb = Ctl(Of TextBlock)("DelaySummary")
        Dim listTb = Ctl(Of TextBlock)("DelayList")
        If groupBox Is Nothing Then
            Hint("插件页面里没有 Name=""GroupList"" 的分组下拉框", HintType.Red)
            Return
        End If
        Dim group = TryCast(groupBox.SelectedItem, String)
        If String.IsNullOrEmpty(group) Then
            LoadClashNodes(False)
            group = TryCast(groupBox.SelectedItem, String)
        End If
        If String.IsNullOrEmpty(group) OrElse _clashProxies Is Nothing Then
            Hint("请先刷新节点列表", HintType.Red)
            Return
        End If
        Dim nodes = ModClash.GetGroupNodes(_clashProxies, group)
        If nodes.Count = 0 Then
            Hint("这个分组里没有可选节点", HintType.Red)
            Return
        End If
        If summaryTb IsNot Nothing Then summaryTb.Text = $"正在并发测试 {nodes.Count} 个节点延迟…"
        If listTb IsNot Nothing Then listTb.Text = ""
        Dim gname = group
        Task.Run(Sub()
                     Dim delays = ModClash.TestDelays(nodes)
                     Dim sb As New StringBuilder()
                     Dim okCount = 0
                     For Each kv In delays.OrderBy(Function(k) If(k.Value > 0, k.Value, 999999))
                         If kv.Value > 0 Then
                             okCount += 1
                             sb.AppendLine($"{kv.Key}    {kv.Value} ms")
                         Else
                             sb.AppendLine($"{kv.Key}    超时/不可用")
                         End If
                     Next
                     RunInUi(Sub()
                                 If listTb IsNot Nothing Then listTb.Text = sb.ToString()
                                 If summaryTb IsNot Nothing Then summaryTb.Text = $"测试完成：{okCount} / {nodes.Count} 个节点可用（分组「{gname}」）"
                             End Sub)
                 End Sub)
    End Sub

#End Region

End Class