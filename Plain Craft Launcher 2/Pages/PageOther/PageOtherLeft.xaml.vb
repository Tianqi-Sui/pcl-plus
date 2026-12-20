Imports System.IO
Imports System.Windows.Controls
Imports System.Windows.Input

Public Class PageOtherLeft

    ''' <summary>插件功能页在 PageSubType 里的起始编号（100 + 插件在侧栏里的顺序）。</summary>
    Public Const PluginPageBase As Integer = 100

    Private IsLoad As Boolean = False
    Private IsPageSwitched As Boolean = False
    Private _isSyncingSideItems As Boolean = False

    '侧栏「插件」分类下的动态页面（插件项直接挂在 PanItem 下，和静态项共用同一套单选互斥逻辑）
    Private ReadOnly _pluginIndexToId As New List(Of String)
    Private ReadOnly _pluginItems As New List(Of MyListItem)
    Private ReadOnly _pluginPages As New Dictionary(Of String, PagePluginHost)
    Private _pluginShownSignature As String = Nothing
    Private _currentPluginId As String = Nothing

    Public Sub New()
        InitializeComponent()
        AddHandler ModPluginManager.PluginListChanged, AddressOf PluginListChangedHandler
        '点击任何侧栏项都走统一入口，即使该项此前已经是选中状态也能强制校正选中态并切换到对应页面
        AddHandler ItemTest.Click, AddressOf SideItem_Click
        AddHandler ItemLink.Click, AddressOf SideItem_Click
        AddHandler ItemAbout.Click, AddressOf SideItem_Click
        AddHandler ItemPlugin.Click, AddressOf SideItem_Click
    End Sub

    Private Sub PluginListChangedHandler(sender As Object, e As EventArgs)
        RunInUi(Sub() RefreshPluginItems(), False)
    End Sub

    Private Sub PageOtherLeft_Loaded(sender As Object, e As RoutedEventArgs) Handles Me.Loaded
        '先同步侧栏「插件」分类，避免首次加载时缺少插件项
        Try
            RefreshPluginItems()
        Catch ex As Exception
            Logger.Warn(ex, "刷新侧栏插件列表失败")
        End Try
        If IsLoad Then Return
        IsLoad = True
        If IsPageSwitched Then Return
        If CInt(PageID) < PluginPageBase Then
            ApplySideSelection(CInt(PageID), False, False)
        End If
    End Sub

    Private Sub PageOtherLeft_Unloaded(sender As Object, e As RoutedEventArgs) Handles Me.Unloaded
        IsPageSwitched = False
    End Sub

#Region "侧栏单选同步"

    ''' <summary>
    ''' 获取百宝箱左侧栏里的所有单选项（包括静态项与动态插件项）。
    ''' </summary>
    Private Function GetSideItems() As List(Of MyListItem)
        Return PanItem.Children.OfType(Of MyListItem)().ToList()
    End Function

    Private Function FindSideItem(id As Integer) As MyListItem
        For Each it In GetSideItems()
            If it.Tag IsNot Nothing AndAlso Val(it.Tag.ToString()) = id Then Return it
        Next
        Return Nothing
    End Function

    Private Sub UpdateCurrentPluginId(id As Integer)
        If id >= PluginPageBase Then
            Dim idx = id - PluginPageBase
            _currentPluginId = If(idx >= 0 AndAlso idx < _pluginIndexToId.Count, _pluginIndexToId(idx), Nothing)
        Else
            _currentPluginId = Nothing
        End If
    End Sub

    ''' <summary>
    ''' 统一设置百宝箱侧栏的选中项：保证整个侧栏任何时刻只有一项处于选中状态。
    ''' </summary>
    Private Sub ApplySideSelection(id As Integer, switchPage As Boolean, anime As Boolean)
        If _isSyncingSideItems Then Return
        Dim item = FindSideItem(id)
        If item Is Nothing Then
            id = CInt(FormMain.PageSubType.OtherHelp)
            item = FindSideItem(id)
            If item Is Nothing Then Return
        End If
        _isSyncingSideItems = True
        Try
            UpdateCurrentPluginId(id)
            For Each it In GetSideItems()
                If it Is item Then
                    If Not it.Checked Then it.SetChecked(True, False, anime)
                ElseIf it.Checked Then
                    it.SetChecked(False, False, False)
                End If
            Next
            Dim target = CType(id, FormMain.PageSubType)
            If switchPage AndAlso FrmMain.PageCurrent = FormMain.PageType.Other Then
                Dim targetPage = PageGet(target)
                If PageID <> target OrElse FrmMain.PanMainRight.Child IsNot targetPage Then
                    PageChangeRun(targetPage)
                End If
            End If
            PageID = target
        Finally
            _isSyncingSideItems = False
        End Try
    End Sub

    ''' <summary>
    ''' 鼠标点击侧栏项：拦截默认逻辑，强制走统一入口，避免双选或“已高亮却点不动”的情况。
    ''' </summary>
    Private Sub SideItem_Click(sender As Object, e As MouseButtonEventArgs)
        Dim item = TryCast(sender, MyListItem)
        If item Is Nothing OrElse item.Tag Is Nothing Then Return
        e.Handled = True
        ApplySideSelection(CInt(Val(item.Tag.ToString())), True, True)
    End Sub

#End Region

#Region "侧栏插件分类"

    ''' <summary>
    ''' 刷新左侧「插件」分类：已启用且加载成功的插件都会以自己的插件名出现在这里。
    ''' </summary>
    Private Sub RefreshPluginItems()
        If PanItem Is Nothing Then Return
        Dim visible = ModPluginManager.PluginList.Where(Function(p) p.Enabled AndAlso p.LoadError = "").ToList()
        Dim visibleIds = visible.Select(Function(p) p.Id).ToList()

        '记录当前查看的插件（在列表重建前读取旧编号映射）
        Dim currentId As String = _currentPluginId
        If currentId Is Nothing AndAlso CInt(PageID) >= PluginPageBase Then
            Dim oldIdx = CInt(PageID) - PluginPageBase
            If oldIdx >= 0 AndAlso oldIdx < _pluginIndexToId.Count Then currentId = _pluginIndexToId(oldIdx)
        End If

        '清理不再显示的插件页面缓存
        For Each k In _pluginPages.Keys.ToList()
            If Not visibleIds.Contains(k) Then _pluginPages.Remove(k)
        Next

        Dim newSignature = String.Join(vbLf, visible.Select(Function(p) p.Id & "|" & p.Name & "|" & p.IconPath))
        If newSignature <> _pluginShownSignature Then
            _pluginShownSignature = newSignature
            For Each old In _pluginItems
                RemoveHandler old.Check, AddressOf PluginItem_Check
                RemoveHandler old.Click, AddressOf SideItem_Click
                PanItem.Children.Remove(old)
            Next
            _pluginItems.Clear()
            _pluginIndexToId.Clear()
            TxtPluginCategory.Visibility = If(visible.Count > 0, Visibility.Visible, Visibility.Collapsed)
            For i = 0 To visible.Count - 1
                Dim p = visible(i)
                Dim it As New MyListItem With {
                    .IsScaleAnimationEnabled = False,
                    .Type = MyListItem.CheckType.RadioBox,
                    .MinPaddingRight = 35,
                    .Height = 36,
                    .VerticalAlignment = VerticalAlignment.Top,
                    .Title = p.Name,
                    .Tag = (PluginPageBase + i).ToString(),
                    .LogoScale = 0.94,
                    .Logo = If(Not String.IsNullOrEmpty(p.IconPath) AndAlso File.Exists(p.IconPath), p.IconPath, PathImage & "Heads/PCL2.png")
                }
                AddHandler it.Check, AddressOf PluginItem_Check
                AddHandler it.Click, AddressOf SideItem_Click
                _pluginIndexToId.Add(p.Id)
                _pluginItems.Add(it)
                PanItem.Children.Add(it)
            Next
        End If

        '当前正在查看插件页时，校正页面编号与侧栏勾选
        If CInt(PageID) >= PluginPageBase Then
            Dim newIdx = If(currentId Is Nothing, -1, visibleIds.IndexOf(currentId))
            If newIdx < 0 Then
                '当前插件被禁用或删除，切回默认功能
                _currentPluginId = Nothing
                ApplySideSelection(CInt(FormMain.PageSubType.OtherHelp), FrmMain.PageCurrent = FormMain.PageType.Other, False)
                Return
            End If
            ApplySideSelection(PluginPageBase + newIdx, False, False)
        End If
    End Sub

    Private Sub PluginItem_Check(sender As Object, e As RouteEventArgs)
        If _isSyncingSideItems Then Return
        If sender Is Nothing OrElse sender.Tag Is Nothing Then Return
        ApplySideSelection(CInt(Val(sender.Tag.ToString())), True, True)
    End Sub

    ''' <summary>按页面编号选中对应的侧栏项（含动态插件项），供主窗口切换页面时调用。</summary>
    Public Sub SelectSideItem(SubType As FormMain.PageSubType, RaiseCheck As Boolean)
        Dim id As Integer = CInt(SubType)
        If id < 0 Then id = CInt(PageID)
        ApplySideSelection(id, FrmMain.PageCurrent = FormMain.PageType.Other, RaiseCheck)
    End Sub

#End Region

#Region "页面切换"

    ''' <summary>
    ''' 当前页面的编号。0 = 默认功能，1 = 关于与鸣谢，2 = 插件管理，3 = 联机，100 起为侧栏「插件」分类下的插件页面。
    ''' </summary>
    Public PageID As FormMain.PageSubType = FormMain.PageSubType.OtherHelp

    Private Sub PageCheck(sender As FrameworkElement, e As RouteEventArgs) Handles ItemTest.Check, ItemLink.Check, ItemAbout.Check, ItemPlugin.Check
        If _isSyncingSideItems Then Return
        If sender.Tag Is Nothing Then Return
        ApplySideSelection(CInt(Val(sender.Tag.ToString())), True, True)
    End Sub

    ''' <summary>
    ''' 获取当前导航指定的右页面。
    ''' </summary>
    Public Function PageGet(Optional ID As FormMain.PageSubType = -1)
        If ID = -1 Then ID = PageID
        Dim idInt As Integer = CInt(ID)
        If idInt = CInt(FormMain.PageSubType.OtherHelp) Then
            If FrmOtherTest Is Nothing Then FrmOtherTest = New PageOtherTest
            Return FrmOtherTest
        End If
        If idInt = CInt(FormMain.PageSubType.OtherAbout) Then
            If FrmOtherAbout Is Nothing Then FrmOtherAbout = New PageOtherAbout
            Return FrmOtherAbout
        End If
        If idInt = CInt(FormMain.PageSubType.OtherTest) Then
            If FrmOtherPlugins Is Nothing Then FrmOtherPlugins = New PagePlugins
            Return FrmOtherPlugins
        End If
        If idInt = CInt(FormMain.PageSubType.OtherLink) Then
            If FrmLinkMain Is Nothing Then FrmLinkMain = New PageLinkMain
            Return FrmLinkMain
        End If
        If idInt >= PluginPageBase Then
            Dim idx = idInt - PluginPageBase
            If idx >= 0 AndAlso idx < _pluginIndexToId.Count Then
                Dim pid = _pluginIndexToId(idx)
                Dim page As PagePluginHost = Nothing
                If Not _pluginPages.TryGetValue(pid, page) Then
                    page = New PagePluginHost(pid)
                    _pluginPages(pid) = page
                End If
                Return page
            End If
            Throw New Exception("插件页面不存在（编号 " & idInt & "）")
        End If
        Throw New Exception("未知的百宝箱子页面种类：" & ID)
    End Function

    Public Sub PageChange(ID As FormMain.PageSubType)
        If PageID = ID Then Return
        AniControlEnabled += 1
        IsPageSwitched = True
        Try
            PageChangeRun(PageGet(ID))
            PageID = ID
        Catch ex As Exception
            Logger.Error(ex, $"切换分页面失败（ID {ID}）")
        Finally
            AniControlEnabled -= 1
        End Try
    End Sub

    Private Shared Sub PageChangeRun(Target As MyPageRight)
        AniStop("FrmMain PageChangeRight")
        If Target.Parent IsNot Nothing Then Target.SetValue(ContentPresenter.ContentProperty, Nothing)
        FrmMain.PageRight = Target
        CType(FrmMain.PanMainRight.Child, MyPageRight).PageOnExit()
        AniStart({
                         AaCode(Sub()
                                    CType(FrmMain.PanMainRight.Child, MyPageRight).PageOnForceExit()
                                    FrmMain.PanMainRight.Child = FrmMain.PageRight
                                    FrmMain.PageRight.Opacity = 0
                                End Sub, 130),
                         AaCode(Sub()
                                    FrmMain.PageRight.Opacity = 1
                                    FrmMain.PageRight.PageOnEnter()
                                End Sub, 30, True)
                     }, "PageLeft PageChange")
    End Sub

#End Region

    Public Shared Sub RefreshHelp()
        '帮助页已移除
    End Sub

    Public Shared Sub TryFeedback()
        Hint("反馈入口已移除")
    End Sub

    Public Shared Sub TryVote()
        Hint("投票入口已移除")
    End Sub

End Class