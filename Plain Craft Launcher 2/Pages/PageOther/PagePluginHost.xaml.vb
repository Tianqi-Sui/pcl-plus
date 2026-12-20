Imports System.IO
Imports System.Text
Imports System.Threading.Tasks
Imports System.Windows.Controls
Imports System.Windows.Markup
Imports System.Windows.Media
Imports System.Windows.Media.Imaging
Imports System.Xml.Linq

''' <summary>
''' 通用插件功能页：左侧边栏「插件」分类下每个插件对应一个，内容由插件的 Custom.xaml 渲染，
''' 控件通过 Tag 属性声明功能指令（mirror / setting / state / clash / open / run / download / extract）。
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
        Dim all As New List(Of FrameworkElement)
        CollectElements(root, all)
        For Each el In all
            If Not String.IsNullOrEmpty(el.Name) AndAlso Not _named.ContainsKey(el.Name) Then _named(el.Name) = el
        Next
        For Each el In all
            ApplyThemeColor(el)
            WireElement(el)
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
        End Select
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
        End Select
    End Sub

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