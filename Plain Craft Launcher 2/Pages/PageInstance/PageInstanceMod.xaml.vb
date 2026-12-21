Public Class PageInstanceMod
    Implements IRefreshable

#Region "资源管理分类"

    Public Enum ResourceCategory As Integer
        Mods = 0
        ResourcePack = 1
        ShaderPack = 2
        DataPack = 3
        CrashLog = 4
    End Enum

    Public Property Category As ResourceCategory = ResourceCategory.Mods
    Private WorldPaths As New List(Of String)

    Public Shared Function GetCategoryDisplayName(Category As ResourceCategory) As String
        Select Case Category
            Case ResourceCategory.ResourcePack
                Return "材质包"
            Case ResourceCategory.ShaderPack
                Return "光影"
            Case ResourceCategory.DataPack
                Return "数据包"
            Case ResourceCategory.CrashLog
                Return "崩溃日志"
            Case Else
                Return "Mod"
        End Select
    End Function

    Public Shared Function DetectCategory(Folder As String) As ResourceCategory
        If String.IsNullOrEmpty(Folder) Then Return ResourceCategory.Mods
        Dim Clean As String = Folder.Replace("/", "\").TrimEnd("\"c)
        Dim Leaf As String = PathUtils.GetLastPart(Clean).ToLowerInvariant()
        Select Case Leaf
            Case "resourcepacks", "texturepacks"
                Return ResourceCategory.ResourcePack
            Case "shaderpacks"
                Return ResourceCategory.ShaderPack
            Case "datapacks"
                Return ResourceCategory.DataPack
            Case "crash-reports"
                Return ResourceCategory.CrashLog
            Case Else
                Return ResourceCategory.Mods
        End Select
    End Function

    Public Function GetCategoryFolder() As String
        Dim Instance = PageInstanceLeft.Instance
        If Instance Is Nothing Then Return ""
        Dim Root As String = PathUtils.AddSlashSuffix(Instance.PathIndie)
        Select Case Category
            Case ResourceCategory.ResourcePack
                Return Root & "resourcepacks\"
            Case ResourceCategory.ShaderPack
                Return Root & "shaderpacks\"
            Case ResourceCategory.DataPack
                Dim WorldPath As String = GetSelectedWorldPath()
                If String.IsNullOrEmpty(WorldPath) Then Return Path.Combine(PathTemp, "PCLNoWorld", "datapacks") & "\"
                Return WorldPath.TrimEnd("\"c) & "\datapacks\"
            Case ResourceCategory.CrashLog
                Return Root & "crash-reports\"
            Case Else
                Return Root & "mods\"
        End Select
    End Function

    Private Function GetSelectedWorldPath() As String
        Dim Item = TryCast(ComboDataPackWorld.SelectedItem, MyComboBoxItem)
        If Item Is Nothing OrElse Item.Tag Is Nothing Then Return ""
        Return Item.Tag.ToString
    End Function

    Private Sub RefreshWorldsList()
        AniControlEnabled += 1
        Try
            Dim PrevPath As String = GetSelectedWorldPath()
            ComboDataPackWorld.Items.Clear()
            WorldPaths.Clear()
            Dim Instance = PageInstanceLeft.Instance
            If Instance IsNot Nothing Then
                Dim SavesDir As String = PathUtils.AddSlashSuffix(Instance.PathIndie) & "saves\"
                If Directory.Exists(SavesDir) Then
                    For Each WorldDir In Directory.GetDirectories(SavesDir).OrderByDescending(Function(d) Directory.GetLastWriteTime(d))
                        Dim Item As New MyComboBoxItem With {.Content = Path.GetFileName(WorldDir), .Tag = WorldDir}
                        ComboDataPackWorld.Items.Add(Item)
                        WorldPaths.Add(WorldDir)
                    Next
                End If
            End If
            Dim TargetIndex As Integer = 0
            If Not String.IsNullOrEmpty(PrevPath) Then
                For i = 0 To ComboDataPackWorld.Items.Count - 1
                    Dim Item = TryCast(ComboDataPackWorld.Items(i), MyComboBoxItem)
                    If Item IsNot Nothing AndAlso String.Equals(Item.Tag?.ToString, PrevPath, StringComparison.OrdinalIgnoreCase) Then
                        TargetIndex = i
                        Exit For
                    End If
                Next
            End If
            If ComboDataPackWorld.Items.Count > 0 Then ComboDataPackWorld.SelectedIndex = TargetIndex
        Catch ex As Exception
            Logger.Warn(ex, "读取存档列表失败")
        Finally
            AniControlEnabled -= 1
        End Try
    End Sub

    Private Sub RefreshCategoryAvailability()
        Try
            Dim Modable As Boolean = PageInstanceLeft.Instance IsNot Nothing AndAlso PageInstanceLeft.Instance.Modable
            BtnCategoryMod.Visibility = If(Modable, Visibility.Visible, Visibility.Collapsed)
            If Not Modable AndAlso Category = ResourceCategory.Mods Then
                AniControlEnabled += 1
                Category = ResourceCategory.ResourcePack
                BtnCategoryResourcePack.Checked = True
                AniControlEnabled -= 1
            End If
            PanDataPackWorld.Visibility = If(Category = ResourceCategory.DataPack, Visibility.Visible, Visibility.Collapsed)
        Catch ex As Exception
            Logger.Warn(ex, "刷新资源分类可用状态失败")
        End Try
    End Sub

    Private Sub UpdateCategoryTexts()
        If SearchBox Is Nothing Then Return
        Dim HasWorld As Boolean = Not String.IsNullOrEmpty(GetSelectedWorldPath())
        Select Case Category
            Case ResourceCategory.Mods
                SearchBox.HintText = "搜索 Mod 名称 / 描述 / 标签"
                BtnManageDownload.Text = "下载新 Mod"
                BtnManageInstall.Text = "从文件安装"
                BtnManageInstall.Visibility = Visibility.Visible
                BtnManageDownload.Visibility = Visibility.Visible
                LabEmptyTitle.Text = "尚未安装 Mod"
                LabEmptyDesc.Text = "你可以下载新的 Mod，或者从已经下载好的文件安装 Mod。" & vbCrLf & "如果你已经安装了 Mod，可能是版本隔离设置有误，请在设置中调整版本隔离选项。"
                BtnHintDownload.Text = "下载 Mod"
                BtnHintInstall.Text = "从文件安装 Mod"
                BtnHintOpen.Text = "打开 Mod 文件夹"
                BtnHintDownload.Visibility = Visibility.Visible
                BtnHintInstall.Visibility = Visibility.Visible
                BtnHintOpen.Visibility = Visibility.Visible
            Case ResourceCategory.ResourcePack
                SearchBox.HintText = "搜索材质包名称"
                BtnManageDownload.Text = "下载材质包"
                BtnManageInstall.Text = "从文件安装"
                BtnManageInstall.Visibility = Visibility.Visible
                BtnManageDownload.Visibility = Visibility.Visible
                LabEmptyTitle.Text = "尚未安装材质包"
                LabEmptyDesc.Text = "你可以下载新的材质包，或者从本地安装 .zip 格式的材质包。" & vbCrLf & "材质包文件位于 resourcepacks 文件夹中。"
                BtnHintDownload.Text = "下载材质包"
                BtnHintInstall.Text = "从文件安装材质包"
                BtnHintOpen.Text = "打开材质包文件夹"
                BtnHintDownload.Visibility = Visibility.Visible
                BtnHintInstall.Visibility = Visibility.Visible
                BtnHintOpen.Visibility = Visibility.Visible
            Case ResourceCategory.ShaderPack
                SearchBox.HintText = "搜索光影名称"
                BtnManageDownload.Text = "下载光影"
                BtnManageInstall.Text = "从文件安装"
                BtnManageInstall.Visibility = Visibility.Visible
                BtnManageDownload.Visibility = Visibility.Visible
                LabEmptyTitle.Text = "尚未安装光影"
                LabEmptyDesc.Text = "你可以下载新的光影包，或者从本地安装 .zip 格式的光影包。" & vbCrLf & "光影包文件位于 shaderpacks 文件夹中。"
                BtnHintDownload.Text = "下载光影"
                BtnHintInstall.Text = "从文件安装光影"
                BtnHintOpen.Text = "打开光影文件夹"
                BtnHintDownload.Visibility = Visibility.Visible
                BtnHintInstall.Visibility = Visibility.Visible
                BtnHintOpen.Visibility = Visibility.Visible
            Case ResourceCategory.DataPack
                SearchBox.HintText = "搜索数据包名称"
                BtnManageDownload.Text = "下载数据包"
                BtnManageInstall.Text = "从文件安装"
                BtnManageDownload.Visibility = If(HasWorld, Visibility.Visible, Visibility.Collapsed)
                BtnManageInstall.Visibility = If(HasWorld, Visibility.Visible, Visibility.Collapsed)
                If HasWorld Then
                    LabEmptyTitle.Text = "该存档尚未安装数据包"
                    LabEmptyDesc.Text = "你可以下载新的数据包，或者从本地安装 .zip 格式的数据包到当前存档。" & vbCrLf & "数据包文件位于该存档的 datapacks 文件夹中。"
                    BtnHintDownload.Text = "下载数据包"
                    BtnHintInstall.Text = "从文件安装数据包"
                    BtnHintDownload.Visibility = Visibility.Visible
                    BtnHintInstall.Visibility = Visibility.Visible
                Else
                    LabEmptyTitle.Text = "未找到存档"
                    LabEmptyDesc.Text = "当前版本没有可供管理数据包的存档。" & vbCrLf & "请先在游戏中创建存档，或打开存档文件夹导入存档。"
                    BtnHintDownload.Visibility = Visibility.Collapsed
                    BtnHintInstall.Visibility = Visibility.Collapsed
                End If
                BtnHintOpen.Text = If(HasWorld, "打开数据包文件夹", "打开存档文件夹")
                BtnHintOpen.Visibility = Visibility.Visible
            Case ResourceCategory.CrashLog
                SearchBox.HintText = "搜索崩溃日志文件名"
                BtnManageDownload.Text = "下载"
                BtnManageInstall.Text = "从文件安装"
                BtnManageInstall.Visibility = Visibility.Collapsed
                BtnManageDownload.Visibility = Visibility.Collapsed
                LabEmptyTitle.Text = "尚未发现崩溃日志"
                LabEmptyDesc.Text = "游戏发生崩溃后，崩溃报告会生成在 crash-reports 文件夹中。" & vbCrLf & "你可以打开文件夹查看、整理或删除旧的崩溃日志。"
                BtnHintDownload.Visibility = Visibility.Collapsed
                BtnHintInstall.Visibility = Visibility.Collapsed
                BtnHintOpen.Text = "打开崩溃日志文件夹"
            Case Else
        End Select
        BtnManageOpen.Text = If(Category = ResourceCategory.DataPack AndAlso Not HasWorld, "打开存档文件夹", "打开文件夹")
        PanDataPackWorld.Visibility = If(Category = ResourceCategory.DataPack, Visibility.Visible, Visibility.Collapsed)
    End Sub

#End Region

#Region "初始化"

    Private IsLoad As Boolean = False
    Public Sub PageOther_Loaded() Handles Me.Loaded

        If FrmMain.PageLast.Page <> FormMain.PageType.ResourceDetail Then PanBack.ScrollToHome()
        AniControlEnabled += 1
        SelectedMods.Clear()
        RefreshCategoryAvailability()
        ReloadModList()
        ChangeAllSelected(False)
        AniControlEnabled -= 1

        '非重复加载部分
        If IsLoad Then Return
        IsLoad = True

        AddHandler FrmMain.KeyDown, AddressOf FrmMain_KeyDown
        '调整按钮边距（这玩意儿没法从 XAML 改）
        For Each Btn As MyRadioButton In PanFilter.Children
            Btn.LabText.Margin = New Thickness(-2, 0, 8, 0)
        Next

    End Sub
    ''' <summary>
    ''' 刷新资源列表。
    ''' </summary>
    Public Sub ReloadModList(Optional ForceReload As Boolean = False)
        RefreshCategoryAvailability()
        If Category = ResourceCategory.DataPack Then RefreshWorldsList()
        UpdateCategoryTexts()
        Load.Text = "正在加载" & GetCategoryDisplayName(Category) & "列表"
        If Not LoaderRun(If(ForceReload, LoaderFolderRunType.ForceRun, LoaderFolderRunType.RunOnUpdated)) Then Return
        Logger.Info("已刷新" & GetCategoryDisplayName(Category) & "列表")
        Filter = FilterType.All
        PanBack.ScrollToHome()
        SearchBox.Text = ""
    End Sub
    '强制刷新
    Private Sub RefreshSelf() Implements IRefreshable.Refresh
        Refresh()
    End Sub
    Public Shared Sub Refresh()
        Try
            ResourceProject.Cache.Clear()
            ResourceVersion.ProjectFilesCache.Clear()
            FileUtils.Delete(PathTemp & "Cache\LocalMod.json")
            Logger.Info("由于点击刷新按钮，清理本地 Mod 信息缓存")
        Catch ex As Exception
            Logger.Warn(ex, "强制刷新时清理本地 Mod 信息缓存失败")
        End Try
        If FrmInstanceMod IsNot Nothing Then FrmInstanceMod.ReloadModList(True) '无需 Else，还没加载刷个鬼的新
        FrmInstanceLeft.ItemMod.Checked = True
        Hint("正在刷新……", Log:=False)
    End Sub

    Private Sub LoaderInit() Handles Me.Initialized
        PageLoaderInit(Load, PanLoad, PanAllBack, Nothing, LocalResourceLoader, AddressOf LoadUIFromLoaderOutput, AutoRun:=False)
    End Sub
    Private Sub Load_Click(sender As Object, e As MouseButtonEventArgs) Handles Load.Click
        If LocalResourceLoader.State = LoadState.Failed Then LoaderRun(LoaderFolderRunType.ForceRun)
    End Sub
    Public Function LoaderRun(Type As LoaderFolderRunType) As Boolean
        Dim Folder As String = GetCategoryFolder()
        Return LoaderFolderRun(LocalResourceLoader, Folder, Type)
    End Function

    Private Sub Category_Check(sender As MyRadioButton, raiseByMouse As Boolean) Handles BtnCategoryMod.Check, BtnCategoryResourcePack.Check, BtnCategoryShader.Check, BtnCategoryDataPack.Check, BtnCategoryCrashLog.Check
        If AniControlEnabled <> 0 Then Return
        SetCategory(CType(Val(sender.Tag.ToString), ResourceCategory))
    End Sub
    Public Sub SetCategory(NewCategory As ResourceCategory)
        If NewCategory = Category Then Return
        If NewCategory = ResourceCategory.Mods AndAlso (PageInstanceLeft.Instance Is Nothing OrElse Not PageInstanceLeft.Instance.Modable) Then Return
        Category = NewCategory
        If AniControlEnabled = 0 Then
            SelectedMods.Clear()
            ChangeAllSelected(False)
        End If
        ReloadModList(False)
    End Sub

    Private Sub ComboDataPackWorld_SelectionChanged(sender As Object, e As SelectionChangedEventArgs) Handles ComboDataPackWorld.SelectionChanged
        If AniControlEnabled <> 0 Then Return
        If Category <> ResourceCategory.DataPack Then Return
        SelectedMods.Clear()
        ChangeAllSelected(False)
        ReloadModList(False)
    End Sub

#End Region

#Region "UI 化"

    ''' <summary>
    ''' 已加载的 Mod UI 缓存，不确保按显示顺序排列。Key 为 Mod 的 RawFileName。
    ''' </summary>
    Public ModItems As New ConcurrentDictionary(Of String, MyLocalModItem)
    ''' <summary>
    ''' 将加载器结果的 Mod 列表加载为 UI。
    ''' </summary>
    Private Sub LoadUIFromLoaderOutput()
        Try
            UpdateCategoryTexts()
            '判断应该显示哪一个页面
            Dim Output = LocalResourceLoader.Output
            If Output IsNot Nothing AndAlso Output.Any() Then
                PanBack.Visibility = Visibility.Visible
                PanListBack.Visibility = Visibility.Visible
                PanEmpty.Visibility = Visibility.Collapsed
            Else
                ModItems.Clear()
                PanList.Children.Clear()
                PanBack.Visibility = Visibility.Visible
                PanListBack.Visibility = Visibility.Collapsed
                PanEmpty.Visibility = Visibility.Visible
                RefreshBars()
                Return
            End If
            '修改缓存
            ModItems.Clear()
            For Each ModEntity As LocalResourceFile In Output
                ModItems(ModEntity.EnabledName) = McModListItem(ModEntity)
            Next
            '显示结果
            Filter = FilterType.All
            SearchBox.Text = "" '这会触发结果刷新，所以需要在 ModItems 更新之后，详见 #3124 的视频
            RefreshUI()
        Catch ex As Exception
            Logger.Error(ex, "加载资源列表 UI 失败")
        End Try
    End Sub
    Private Function McModListItem(Entry As LocalResourceFile) As MyLocalModItem
        AniControlEnabled += 1
        Dim NewItem As New MyLocalModItem With {.SnapsToDevicePixels = True, .Entry = Entry,
            .ButtonHandler = AddressOf McModContent, .Checked = SelectedMods.Contains(Entry.EnabledName)}
        AddHandler Entry.OnUpdate, Sub() RunInUi(AddressOf NewItem.Refresh)
        AniControlEnabled -= 1
        Return NewItem
    End Function
    Private Sub McModContent(sender As MyLocalModItem, e As EventArgs)
        '点击事件
        AddHandler sender.Changed, AddressOf CheckChanged
        AddHandler sender.Click, Sub(ss As MyLocalModItem, ee As EventArgs) ss.Checked = Not ss.Checked
        '图标按钮
        Dim BtnOpen As New MyIconButton With {.LogoScale = 1.05, .Logo = Logo.IconButtonOpen, .Tag = sender}
        BtnOpen.ToolTip = "打开文件位置"
        AddHandler BtnOpen.Click, AddressOf Open_Click
        Dim BtnCont As New MyIconButton With {.LogoScale = 1, .Logo = Logo.IconButtonInfo, .Tag = sender}
        BtnCont.ToolTip = "详情"
        AddHandler BtnCont.Click, AddressOf Info_Click
        AddHandler sender.MouseRightButtonUp, AddressOf Info_Click
        Dim BtnDelete As New MyIconButton With {.LogoScale = 1, .Logo = Logo.IconButtonDelete, .Tag = sender}
        BtnDelete.ToolTip = "删除"
        AddHandler BtnDelete.Click, AddressOf Delete_Click
        If Category <> ResourceCategory.CrashLog Then
            Dim BtnED As New MyIconButton With {.LogoScale = 1, .Logo = If(sender.Entry.IsEnabled, Logo.IconButtonStop, Logo.IconButtonCheck), .Tag = sender}
            BtnED.ToolTip = If(sender.Entry.IsEnabled, "禁用", "启用")
            AddHandler BtnED.Click, AddressOf ED_Click
            sender.Buttons = {BtnCont, BtnOpen, BtnED, BtnDelete}
        Else
            sender.Buttons = {BtnCont, BtnOpen, BtnDelete}
        End If
    End Sub

    ''' <summary>
    ''' 刷新整个 UI。
    ''' </summary>
    Public Sub RefreshUI()
        If PanList Is Nothing Then Return
        Dim ShowingMods = If(IsSearching, SearchResult, If(LocalResourceLoader.Output, New List(Of LocalResourceFile))).Where(Function(m) CanPassFilter(m)).ToList
        '重新列出列表
        AniControlEnabled += 1
        If ShowingMods.Any() Then
            PanList.Visibility = Visibility.Visible
            PanList.Children.Clear()
            For Each TargetMod In ShowingMods
                Dim Item As MyLocalModItem = Nothing
                If Not ModItems.TryGetValue(TargetMod.EnabledName, Item) Then Continue For
                Item.Checked = SelectedMods.Contains(TargetMod.EnabledName) '更新选中状态
                PanList.Children.Add(Item)
            Next
        Else
            PanList.Visibility = Visibility.Collapsed
        End If
        AniControlEnabled -= 1
        SelectedMods = SelectedMods.Where(Function(m) ShowingMods.Any(Function(s) s.EnabledName = m)).ToList '取消选中已经不显示的 Mod
        RefreshBars()
    End Sub

    ''' <summary>
    ''' 刷新顶栏和底栏显示。
    ''' </summary>
    Public Sub RefreshBars()

        '-----------------
        ' 顶部栏
        '-----------------

        '计数
        Dim AnyCount As Integer = 0
        Dim EnabledCount As Integer = 0
        Dim UpdateCount As Integer = 0
        For Each ModItem In If(IsSearching, SearchResult, If(LocalResourceLoader.Output, New List(Of LocalResourceFile)))
            AnyCount += 1
            If Category = ResourceCategory.Mods AndAlso ModItem.HasUpdate Then UpdateCount += 1
            If ModItem.IsEnabled Then EnabledCount += 1
        Next
        Dim DisabledCount As Integer = AnyCount - EnabledCount
        '显示
        BtnFilterAll.Text = If(IsSearching, "搜索结果", "全部") & $" ({AnyCount})"
        BtnFilterCanUpdate.Text = $"可更新 ({UpdateCount})"
        BtnFilterCanUpdate.Visibility = If(Category = ResourceCategory.Mods AndAlso (Filter = FilterType.CanUpdate OrElse UpdateCount > 0), Visibility.Visible, Visibility.Collapsed)
        BtnFilterEnabled.Text = $"启用 ({EnabledCount})"
        BtnFilterEnabled.Visibility = If(Category <> ResourceCategory.CrashLog AndAlso (Filter = FilterType.Enabled OrElse (EnabledCount > 0 AndAlso EnabledCount < AnyCount)), Visibility.Visible, Visibility.Collapsed)
        BtnFilterDisabled.Text = $"禁用 ({DisabledCount})"
        BtnFilterDisabled.Visibility = If(Category <> ResourceCategory.CrashLog AndAlso (Filter = FilterType.Disabled OrElse DisabledCount > 0), Visibility.Visible, Visibility.Collapsed)
        BtnSelectUpdate.Visibility = If(Category = ResourceCategory.Mods, Visibility.Visible, Visibility.Collapsed)
        BtnSelectEnable.Visibility = If(Category <> ResourceCategory.CrashLog, Visibility.Visible, Visibility.Collapsed)
        BtnSelectDisable.Visibility = If(Category <> ResourceCategory.CrashLog, Visibility.Visible, Visibility.Collapsed)

        '-----------------
        ' 底部栏
        '-----------------

        '计数
        Dim NewCount As Integer = SelectedMods.Count
        Dim Selected = NewCount > 0
        If Selected Then LabSelect.Text = $"已选择 {NewCount} 个文件" '取消所有选择时不更新数字
        '按钮可用性
        If Selected Then
            Dim HasUpdate As Boolean = False
            Dim HasEnabled As Boolean = False
            Dim HasDisabled As Boolean = False
            For Each ModEntity In LocalResourceLoader.Output
                If Not SelectedMods.Contains(ModEntity.EnabledName) Then Continue For
                If ModEntity.HasUpdate Then HasUpdate = True
                If ModEntity.IsEnabled Then HasEnabled = True
                If Not ModEntity.IsEnabled Then HasDisabled = True
            Next
            BtnSelectDisable.IsEnabled = HasEnabled
            BtnSelectEnable.IsEnabled = HasDisabled
            BtnSelectUpdate.IsEnabled = HasUpdate
        End If
        '更新显示状态
        If AniControlEnabled = 0 Then
            PanListBack.Margin = New Thickness(0, 0, 0, If(Selected, 95, 15))
            If Selected Then
                '仅在数量增加时播放出现/跳跃动画
                If BottomBarShownCount >= NewCount Then
                    BottomBarShownCount = NewCount
                    Return
                Else
                    BottomBarShownCount = NewCount
                End If
                '出现/跳跃动画
                CardSelect.Visibility = Visibility.Visible
                AniStart({
                    AaOpacity(CardSelect, 1 - CardSelect.Opacity, 60),
                    AaTranslateY(CardSelect, -27 - TransSelect.Y, 120, Ease:=New AniEaseOutFluent(AniEasePower.Weak)),
                    AaTranslateY(CardSelect, 3, 150, 120, Ease:=New AniEaseInoutFluent(AniEasePower.Weak)),
                    AaTranslateY(CardSelect, -1, 90, 270, Ease:=New AniEaseInoutFluent(AniEasePower.Weak))
                }, "Mod Sidebar")
            Else
                '不重复播放隐藏动画
                If BottomBarShownCount = 0 Then Return
                BottomBarShownCount = 0
                '隐藏动画
                AniStart({
                    AaOpacity(CardSelect, -CardSelect.Opacity, 90),
                    AaTranslateY(CardSelect, -10 - TransSelect.Y, 90, Ease:=New AniEaseInFluent(AniEasePower.Weak)),
                    AaCode(Sub() CardSelect.Visibility = Visibility.Collapsed, After:=True)
                }, "Mod Sidebar")
            End If
        Else
            AniStop("Mod Sidebar")
            BottomBarShownCount = NewCount
            If Selected Then
                CardSelect.Visibility = Visibility.Visible
                CardSelect.Opacity = 1
                TransSelect.Y = -25
            Else
                CardSelect.Visibility = Visibility.Collapsed
                CardSelect.Opacity = 0
                TransSelect.Y = -10
            End If
        End If
    End Sub
    Private BottomBarShownCount As Integer = 0

#End Region

#Region "管理"

    ''' <summary>
    ''' 打开当前资源分类对应的文件夹。
    ''' </summary>
    Private Sub BtnManageOpen_Click(sender As Object, e As EventArgs) Handles BtnManageOpen.Click, BtnHintOpen.Click
        Try
            Dim Folder As String
            If Category = ResourceCategory.DataPack AndAlso String.IsNullOrEmpty(GetSelectedWorldPath()) Then
                Folder = PathUtils.AddSlashSuffix(PageInstanceLeft.Instance.PathIndie) & "saves\"
            Else
                Folder = GetCategoryFolder()
            End If
            DirectoryUtils.Create(Folder)
            OpenExplorer(Folder)
        Catch ex As Exception
            Logger.Error(ex, "打开资源文件夹失败", LogBehavior.Alert)
        End Try
    End Sub

    ''' <summary>
    ''' 全选。
    ''' </summary>
    Private Sub BtnManageSelectAll_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnManageSelectAll.Click
        ChangeAllSelected(SelectedMods.Count < PanList.Children.Count)
    End Sub

    ''' <summary>
    ''' 从文件安装当前分类的资源。
    ''' </summary>
    Private Sub BtnManageInstall_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnManageInstall.Click, BtnHintInstall.Click
        If Category = ResourceCategory.CrashLog Then Return
        If Category = ResourceCategory.DataPack AndAlso String.IsNullOrEmpty(GetSelectedWorldPath()) Then
            Hint("请先选择一个存档！", HintType.Red)
            Return
        End If
        Dim FileList As List(Of String) = Nothing
        Select Case Category
            Case ResourceCategory.Mods
                FileList = Dialogs.SelectFile("选择要安装的 Mod", True, filter:={({"jar", "litemod", "disabled", "old"}, "Mod 文件")})
            Case ResourceCategory.ResourcePack
                FileList = Dialogs.SelectFile("选择要安装的材质包", True, filter:={({"zip", "disabled", "old"}, "材质包文件")})
            Case ResourceCategory.ShaderPack
                FileList = Dialogs.SelectFile("选择要安装的光影", True, filter:={({"zip", "disabled", "old"}, "光影文件")})
            Case ResourceCategory.DataPack
                FileList = Dialogs.SelectFile("选择要安装的数据包", True, filter:={({"zip", "disabled", "old"}, "数据包文件")})
        End Select
        If FileList Is Nothing OrElse Not FileList.Any Then Return
        If Category = ResourceCategory.Mods Then
            InstallMods(FileList)
        Else
            InstallCategoryFiles(FileList)
        End If
    End Sub

    Private Sub InstallCategoryFiles(FilePathList As IEnumerable(Of String))
        Try
            Dim Folder As String = GetCategoryFolder()
            DirectoryUtils.Create(Folder)
            For Each SourceFile In FilePathList
                Dim NewName As String = New LocalResourceFile(SourceFile).EnabledName
                If Not NewName.Contains(".") Then NewName += ".zip"
                Dim TargetPath As String = Folder & NewName
                If PathUtils.IsSame(SourceFile, TargetPath) Then Continue For
                FileUtils.Delete(TargetPath, True)
                FileUtils.Copy(SourceFile, TargetPath)
            Next
            If FilePathList.IsSingle Then
                Hint($"已安装 {New LocalResourceFile(FilePathList.First).EnabledName}！", HintType.Green)
            Else
                Hint($"已安装 {FilePathList.Count} 个{GetCategoryDisplayName(Category)}！", HintType.Green)
            End If
            ReloadModList(True)
        Catch ex As Exception
            Logger.Error(ex, $"安装{GetCategoryDisplayName(Category)}失败", LogBehavior.Alert)
            Hint($"安装{GetCategoryDisplayName(Category)}失败：" & ex.Message, HintType.Red)
        End Try
    End Sub
    ''' <summary>
    ''' 尝试安装 Mod。
    ''' 返回输入的文件是否为一个 Mod 文件，仅用于判断拖拽行为。
    ''' </summary>
    Public Shared Function InstallMods(FilePathList As IEnumerable(Of String)) As Boolean
        Dim Extension As String = PathUtils.GetExtension(FilePathList.First)
        '检查文件扩展名
        If Not {"jar", "litemod", "disabled", "old"}.Any(Function(t) t = Extension) Then Return False
        Logger.Info("文件为 jar/litemod 格式，尝试作为 Mod 安装")
        '检查回收站：回收站中的文件有错误的文件名
        If FilePathList.First.Contains(":\$RECYCLE.BIN\") Then
            Hint("请先将文件从回收站还原，再尝试安装！", HintType.Red)
            Return True
        End If
        '获取并检查目标版本
        Dim Instance As McInstance = McInstanceSelected
        If FrmMain.PageCurrent = FormMain.PageType.InstanceSetup Then Instance = PageInstanceLeft.Instance
        If FrmMain.PageCurrent = FormMain.PageType.InstanceSelect OrElse Instance Is Nothing OrElse Not Instance.Modable Then
            '正在选择版本，或当前版本不能安装 Mod
            Hint("若要安装 Mod，请先选择一个可以安装 Mod 的版本！")
        ElseIf Not (FrmMain.PageCurrent = FormMain.PageType.InstanceSetup AndAlso FrmMain.PageCurrentSub = FormMain.PageSubType.InstanceMod) Then
            '未处于 Mod 管理页面
            If MyMsgBox($"是否要将这{If(FilePathList.IsSingle, "个", "些")}文件作为 Mod 安装到 {Instance.Name}？", "Mod 安装确认", "确定", "取消") = 1 Then GoTo Install
        Else
            '处于 Mod 管理页面
Install:
            Try
                For Each ModFile In FilePathList
                    Dim NewFileName = (New LocalResourceFile(ModFile)).EnabledName
                    If Not NewFileName.Contains(".") Then NewFileName += ".jar" '#4227
                    NewFileName = Instance.PathIndie & "mods\" & NewFileName
                    If PathUtils.IsSame(ModFile, NewFileName) Then Continue For '防止安装相同文件导致文件被删除
                    FileUtils.Delete(NewFileName, True)
                    FileUtils.Copy(ModFile, NewFileName)
                Next
                If FilePathList.IsSingle Then
                    Hint($"已安装 {(New LocalResourceFile(FilePathList.First)).EnabledName}！", HintType.Green)
                Else
                    Hint($"已安装 {FilePathList.Count} 个 Mod！", HintType.Green)
                End If
                '刷新列表
                If FrmMain.PageCurrent = FormMain.PageType.InstanceSetup AndAlso FrmMain.PageCurrentSub = FormMain.PageSubType.InstanceMod Then
                    LoaderFolderRun(LocalResourceLoader, Instance.PathIndie & "mods\", LoaderFolderRunType.ForceRun)
                End If
            Catch ex As Exception
                Logger.Error(ex, "复制 Mod 文件失败", LogBehavior.Alert)
            End Try
        End If
        Return True
    End Function

    ''' <summary>
    ''' 下载当前分类的资源。
    ''' </summary>
    Private Sub BtnManageDownload_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnManageDownload.Click, BtnHintDownload.Click
        If Category = ResourceCategory.CrashLog Then Return
        If Category = ResourceCategory.DataPack AndAlso String.IsNullOrEmpty(GetSelectedWorldPath()) Then Return
        '预设置当前版本和搜索框内容
        PageResource.TargetInstance = PageInstanceLeft.Instance
        PageResource.TargetName = If(String.IsNullOrWhiteSpace(SearchBox.Text), Nothing, SearchBox.Text)
        Select Case Category
            Case ResourceCategory.Mods
                FrmMain.PageChange(FormMain.PageType.Download, FormMain.PageSubType.DownloadMod)
            Case ResourceCategory.ResourcePack
                FrmMain.PageChange(FormMain.PageType.Download, FormMain.PageSubType.DownloadResourcePack)
            Case ResourceCategory.ShaderPack
                FrmMain.PageChange(FormMain.PageType.Download, FormMain.PageSubType.DownloadShader)
            Case ResourceCategory.DataPack
                FrmMain.PageChange(FormMain.PageType.Download, FormMain.PageSubType.DownloadDataPack)
        End Select
    End Sub

#End Region

#Region "选择"

    '选择的 Mod 的路径（不含 .disabled 和 .old）
    Public SelectedMods As New List(Of String)

    '单项切换选择状态
    Public Sub CheckChanged(sender As MyLocalModItem, e As RouteEventArgs)
        If AniControlEnabled <> 0 Then Return
        '更新选择了的内容
        Dim SelectedKey As String = sender.Entry.EnabledName
        If sender.Checked Then
            If Not SelectedMods.Contains(SelectedKey) Then SelectedMods.Add(SelectedKey)
        Else
            SelectedMods.Remove(SelectedKey)
        End If
        RefreshBars()
    End Sub

    '切换所有项的选择状态
    Private Sub ChangeAllSelected(Value As Boolean)
        AniControlEnabled += 1
        SelectedMods.Clear()
        For Each Item As MyLocalModItem In ModItems.Values
            '#4992，Mod 从过滤器看可能不应在列表中，但因为刚切换状态所以依然保留在列表中，所以应该从列表 UI 判断，而非从过滤器判断
            Dim ShouldSelected As Boolean = Value AndAlso PanList.Children.Contains(Item)
            Item.Checked = ShouldSelected
            If ShouldSelected Then SelectedMods.Add(Item.Entry.EnabledName)
        Next
        AniControlEnabled -= 1
        RefreshBars()
    End Sub
    Private Sub UnselectedAllWithAnimation() Handles Load.StateChanged, Me.PageExit
        Dim CacheAniControlEnabled = AniControlEnabled
        AniControlEnabled = 0
        ChangeAllSelected(False)
        AniControlEnabled += CacheAniControlEnabled
    End Sub
    Private Sub FrmMain_KeyDown(sender As Object, e As KeyEventArgs) '监听自己的事件的话进入页面后不点击右侧控件就没办法监听到事件 (#4311)
        If FrmMain.PageRight IsNot Me Then Return
        If My.Computer.Keyboard.CtrlKeyDown AndAlso e.Key = Key.A Then ChangeAllSelected(True)
    End Sub
    Private Sub SearchBox_PreviewKeyDown(sender As Object, e As KeyEventArgs) Handles SearchBox.PreviewKeyDown
        'Ctrl + A 会被搜索框捕获，导致无法全选，所以在按下 Ctrl + A 时转移焦点以便捕获
        If SearchBox.Text.Any Then Return
        If My.Computer.Keyboard.CtrlKeyDown AndAlso e.Key = Key.A Then PanBack.Focus()
    End Sub

#End Region

#Region "筛选"

    Private _Filter As FilterType = FilterType.All
    Public Property Filter As FilterType
        Get
            Return _Filter
        End Get
        Set(value As FilterType)
            If _Filter = value Then Return
            _Filter = value
            Select Case value
                Case FilterType.All
                    BtnFilterAll.Checked = True
                Case FilterType.Enabled
                    BtnFilterEnabled.Checked = True
                Case FilterType.Disabled
                    BtnFilterDisabled.Checked = True
                Case Else
                    BtnFilterCanUpdate.Checked = True
            End Select
            RefreshUI()
        End Set
    End Property
    Public Enum FilterType As Integer
        All = 0
        Enabled = 1
        Disabled = 2
        CanUpdate = 3
    End Enum

    ''' <summary>
    ''' 检查该 Mod 项是否符合当前筛选的类别。
    ''' </summary>
    Private Function CanPassFilter(CheckingMod As LocalResourceFile) As Boolean
        Select Case Filter
            Case FilterType.All
                Return True
            Case FilterType.Enabled
                Return CheckingMod.IsEnabled
            Case FilterType.Disabled
                Return Not CheckingMod.IsEnabled
            Case FilterType.CanUpdate
                Return CheckingMod.HasUpdate
            Case Else
                Return False
        End Select
    End Function

    '点击筛选项触发的改变
    Private Sub ChangeFilter(sender As MyRadioButton, raiseByMouse As Boolean) Handles BtnFilterAll.Check, BtnFilterCanUpdate.Check, BtnFilterDisabled.Check, BtnFilterEnabled.Check
        Filter = sender.Tag
        RefreshUI()
    End Sub

#End Region

#Region "下边栏"

    '启用 / 禁用
    Private Sub BtnSelectED_Click(sender As MyIconTextButton, e As RouteEventArgs) Handles BtnSelectEnable.Click, BtnSelectDisable.Click
        If Category = ResourceCategory.CrashLog Then Return
        EDMods(LocalResourceLoader.Output.Where(Function(m) SelectedMods.Contains(m.EnabledName)),
               Not sender.Equals(BtnSelectDisable))
        ChangeAllSelected(False)
    End Sub
    Private Sub EDMods(ModList As IEnumerable(Of LocalResourceFile), IsEnable As Boolean)
        Dim IsSuccessful As Boolean = True
        For Each ModE In ModList.ToList
            Dim ModEntity = ModE '仅用于去除迭代变量无法修改的限制
            Dim NewPath As String = Nothing
            If ModEntity.IsEnabled AndAlso Not IsEnable Then
                '禁用
                NewPath = PathUtils.RemoveExtendedPrefix(ModEntity.File.FullName) & If(FileUtils.Exists(ModEntity.File.FullName & ".old"), ".old", ".disabled")
            ElseIf Not ModEntity.IsEnabled AndAlso IsEnable Then
                '启用
                NewPath = ModEntity.EnabledFullName
            Else
                Continue For
            End If
            '重命名
            Try
                If FileUtils.Exists(NewPath) Then
                    If FileUtils.Exists(ModEntity.File.FullName) Then
                        '同时存在两个名称的 Mod
                        If CryptographyUtils.ComputeFileHash(ModEntity.File.FullName) <> CryptographyUtils.ComputeFileHash(NewPath) Then
                            MyMsgBox($"目前同时存在启用和禁用的两个资源文件：{vbCrLf} - {PathUtils.GetLastPart(NewPath)}{vbCrLf} - {ModEntity.File.Name}{vbCrLf}{vbCrLf}注意，这两个文件的内容并不相同。{vbCrLf}在手动删除或重命名其中一个文件后，才能继续操作。", "存在文件冲突")
                            Continue For
                        End If
                    Else
                        '已经重命名过了
                        Logger.Warn("Mod 的状态已被切换")
                        Continue For
                    End If
                End If
                FileUtils.Move(ModEntity.File.FullName, NewPath)
            Catch ex As FileNotFoundException
                Logger.Error(ex, $"未找到需要重命名的 Mod（{If(ModEntity.File.FullName, "null")}）")
                ReloadModList(True)
                Return
            Catch ex As Exception
                Logger.Warn(ex, $"重命名 Mod 失败（{If(ModEntity.File.FullName, "null")}）")
                IsSuccessful = False
            End Try
            '更改 Loader 中的列表
            Dim NewModEntity As New LocalResourceFile(NewPath)
            NewModEntity.FromJson(ModEntity.ToJson)
            If LocalResourceLoader.Output.Contains(ModEntity) Then
                Dim IndexOfLoader As Integer = LocalResourceLoader.Output.IndexOf(ModEntity)
                LocalResourceLoader.Output.RemoveAt(IndexOfLoader)
                LocalResourceLoader.Output.Insert(IndexOfLoader, NewModEntity)
            End If
            If SearchResult IsNot Nothing AndAlso SearchResult.Contains(ModEntity) Then '#4862
                Dim IndexOfResult As Integer = SearchResult.IndexOf(ModEntity)
                SearchResult.Remove(ModEntity)
                SearchResult.Insert(IndexOfResult, NewModEntity)
            End If
            '更改 UI 中的列表
            Dim NewItem As MyLocalModItem = McModListItem(NewModEntity)
            ModItems(ModEntity.EnabledName) = NewItem
            Dim IndexOfUi As Integer = PanList.Children.IndexOf(PanList.Children.OfType(Of MyLocalModItem).FirstOrDefault(Function(i) i.Entry Is ModEntity))
            If IndexOfUi = -1 Then Continue For '因为未知原因 Mod 的状态已经切换完了
            PanList.Children.RemoveAt(IndexOfUi)
            PanList.Children.Insert(IndexOfUi, NewItem)
            NewItem.UpdateLayout() '#7861
        Next
        If IsSuccessful Then
            RefreshBars()
        Else
            Hint("由于文件被占用，资源的状态切换失败，请尝试关闭正在运行的游戏后再试！", HintType.Red)
            ReloadModList(True)
        End If
        LoaderRun(LoaderFolderRunType.UpdateOnly)
    End Sub

    '更新
    Private Sub BtnSelectUpdate_Click() Handles BtnSelectUpdate.Click
        Dim UpdateList As List(Of LocalResourceFile) = LocalResourceLoader.Output.Where(Function(m) SelectedMods.Contains(m.EnabledName) AndAlso m.HasUpdate).ToList()
        If Not UpdateList.Any() Then Return
        UpdateMods(UpdateList)
        ChangeAllSelected(False)
    End Sub
    ''' <summary>
    ''' 记录正在进行 Mod 更新的 mods 文件夹路径。
    ''' </summary>
    Public Shared UpdatingInstanceModFolders As New List(Of String)
    Public Sub UpdateMods(ModList As IEnumerable(Of LocalResourceFile))
        '更新前警告
        If Not Settings.Get(Of Boolean)("HintUpdateMod") OrElse ModList.Count >= 15 Then
            If MyMsgBox($"新版本 Mod 可能不兼容旧存档或者其他 Mod，这可能导致游戏崩溃，甚至永久损坏存档！{vbCrLf}如果你在游玩整合包，请千万不要自行更新 Mod！{vbCrLf}{vbCrLf}在更新前，请先备份存档，并检查 Mod 的更新日志。{vbCrLf}如果更新后出现问题，你也可以在回收站找回更新前的 Mod。", "Mod 更新警告", "我已了解风险，继续更新", "取消", IsWarn:=True) = 1 Then
                Settings.Set("HintUpdateMod", True)
            Else
                Return
            End If
        End If
        Try
            '构造下载信息
            ModList = ModList.ToList() '防止刷新影响迭代器
            Dim FileList As New List(Of NetFile)
            Dim FileCopyList As New Dictionary(Of String, String)
            For Each Entry As LocalResourceFile In ModList
                Dim File As ResourceVersion = Entry.UpdateFile
                If Not File.DownloadAvailable Then Continue For
                '确认更新后的文件名
                Dim CurrentReplaceName = PathUtils.GetFileNameWithoutExtension(Entry.ProjectVersion.FileName)
                Dim NewestReplaceName = PathUtils.GetFileNameWithoutExtension(Entry.UpdateFile.FileName)
                Dim CurrentSegs = CurrentReplaceName.Split("-"c).ToList()
                Dim NewestSegs = NewestReplaceName.Split("-"c).ToList()
                Dim Shortened As Boolean = False
                Do While True '移除前导相同部分（不能移除所有相同项，这会导致例如 1.2-forge-2 和 1.3-forge-3 中间的 forge 被去掉，导致尝试替换 1.2-2）
                    If Not CurrentSegs.Any() OrElse Not NewestSegs.Any() Then Exit Do
                    If CurrentSegs.First <> NewestSegs.First Then Exit Do
                    CurrentSegs.RemoveAt(0)
                    NewestSegs.RemoveAt(0)
                    Shortened = True
                Loop
                Do While True '移除后导相同部分
                    If Not CurrentSegs.Any() OrElse Not NewestSegs.Any() Then Exit Do
                    If CurrentSegs.Last <> NewestSegs.Last Then Exit Do
                    CurrentSegs.RemoveAt(CurrentSegs.Count - 1)
                    NewestSegs.RemoveAt(NewestSegs.Count - 1)
                    Shortened = True
                Loop
                If Shortened AndAlso CurrentSegs.Any() AndAlso NewestSegs.Any() Then
                    CurrentReplaceName = CurrentSegs.Join("-")
                    NewestReplaceName = NewestSegs.Join("-")
                End If
                '添加到下载列表
                Dim TempAddress As String = PathTemp & "mods\" & Entry.File.Name.Replace(CurrentReplaceName, NewestReplaceName) '需要下载到 mods 文件夹，以便重复文件检查时识别
                Dim RealAddress As String = Path.Combine(PathUtils.RemoveLastPart(Entry.File.FullName), Entry.File.Name.Replace(CurrentReplaceName, NewestReplaceName))
                FileList.Add(File.ToNetFile(TempAddress, ResourceVersion.DownloadReason.Update, PageInstanceLeft.Instance.Version.VanillaName, PageInstanceLeft.Instance.Version.ModLoaders))
                FileCopyList(TempAddress) = RealAddress
            Next
            '构造加载器
            Dim InstallLoaders As New List(Of LoaderBase)
            Dim FinishedFileNames As New List(Of String)
            InstallLoaders.Add(New LoaderDownload("下载新版 Mod 文件", FileList) With {.ProgressWeight = ModList.Count * 1.5}) '每个 Mod 需要 1.5s
            InstallLoaders.Add(New LoaderTask(Of Integer, Integer)("替换旧版 Mod 文件",
            Sub()
                Try
                    For Each Entry As LocalResourceFile In ModList
                        If FileUtils.Exists(Entry.File.FullName) Then
                            FileUtils.Delete(Entry.File.FullName, True)
                        Else
                            Logger.Warn($"未找到更新前的 Mod 文件，跳过对它的删除：{Entry.File.FullName}")
                        End If
                    Next
                    For Each Entry As KeyValuePair(Of String, String) In FileCopyList
                        If DirectoryUtils.Exists(PathUtils.RemoveLastPart(Entry.Value)) Then
                            FileUtils.Move(Entry.Key, Entry.Value)
                            FinishedFileNames.Add(PathUtils.GetLastPart(Entry.Value))
                        Else
                            Logger.Warn($"更新后的目标文件夹已被删除：{Entry.Value}")
                        End If
                    Next
                Catch ex As OperationCanceledException
                    Logger.Warn(ex, "替换旧版 Mod 文件时被主动取消")
                End Try
            End Sub))
            '结束处理
            Dim Loader As New LoaderCombo(Of IEnumerable(Of LocalResourceFile))("Mod 更新：" & PageInstanceLeft.Instance.Name, InstallLoaders)
            Dim PathMods As String = PageInstanceLeft.Instance.PathIndie & "mods\"
            Loader.OnStateChanged =
            Sub()
                '结果提示
                Select Case Loader.State
                    Case LoadState.Finished
                        Select Case FinishedFileNames.Count
                            Case 0 '一般是由于 Mod 文件被占用，然后玩家主动取消
                                Logger.Info($"没有 Mod 被成功更新")
                            Case 1
                                Hint($"已成功更新 {FinishedFileNames.Single}！", HintType.Green)
                            Case Else
                                Hint($"已成功更新 {FinishedFileNames.Count} 个 Mod！", HintType.Green)
                        End Select
                    Case LoadState.Failed
                        Hint("Mod 更新失败：" & Loader.Error.GetDisplay(False), HintType.Red)
                    Case LoadState.Canceled
                        Hint("Mod 更新已中止！", HintType.Blue)
                    Case Else
                        Return
                End Select
                Logger.Info($"已从正在进行 Mod 更新的文件夹列表移除：{PathMods}")
                UpdatingInstanceModFolders.Remove(PathMods)
                '清理缓存
                RunInNewThread(
                Sub()
                    Try
                        For Each TempFile In FileCopyList.Keys
                            FileUtils.Delete(TempFile)
                        Next
                    Catch ex As Exception
                        Logger.Warn(ex, "清理 Mod 更新缓存失败")
                    End Try
                End Sub, "Clean Mod Update Cache", ThreadPriority.BelowNormal)
            End Sub
            '启动加载器
            Logger.Info($"开始更新 {ModList.Count} 个 Mod：{ModList.Select(Function(m) m.File.Name).Join("，")}")
            UpdatingInstanceModFolders.Add(PathMods)
            Loader.Start()
            LoaderTaskbarAdd(Loader)
            FrmMain.BtnExtraDownload.ShowRefresh()
            FrmMain.BtnExtraDownload.Ribble()
            ReloadModList(True)
        Catch ex As Exception
            Logger.Warn(ex, "初始化 Mod 更新失败")
        End Try
    End Sub

    '删除
    Private Sub BtnSelectDelete_Click() Handles BtnSelectDelete.Click
        DeleteMods(LocalResourceLoader.Output.Where(Function(m) SelectedMods.Contains(m.EnabledName)))
        ChangeAllSelected(False)
    End Sub
    Private Sub DeleteMods(ModsToDelete As IEnumerable(Of LocalResourceFile))
        Try
            Dim IsSuccessful As Boolean = True
            Dim IsShiftPressed As Boolean = My.Computer.Keyboard.ShiftKeyDown
            '确认需要删除的文件
            Dim ModList = ModsToDelete.SelectMany(
            Function(Target As LocalResourceFile)
                If Target.IsEnabled Then
                    Return {Target.File.FullName, Target.File.FullName & If(FileUtils.Exists(Target.File.FullName & ".old"), ".old", ".disabled")}
                Else
                    Return {Target.File.FullName, Target.EnabledFullName}
                End If
            End Function).Distinct.Where(Function(m) FileUtils.Exists(m)).Select(Function(m) New LocalResourceFile(m)).ToList()
            '实际删除文件
            For Each ModEntity In ModList
                '删除
                Try
                    FileUtils.Delete(ModEntity.File.FullName, Not IsShiftPressed)
                Catch ex As OperationCanceledException
                    Logger.Warn(ex, "删除 Mod 被主动取消")
                    ReloadModList(True)
                    Return
                Catch ex As Exception
                    Logger.Error(ex, $"删除 Mod 失败（{ModEntity.File.FullName}）", LogBehavior.Alert)
                    IsSuccessful = False
                End Try
                '取消选中
                SelectedMods.Remove(ModEntity.EnabledName)
                '更改 Loader 和 UI 中的列表
                LocalResourceLoader.Output.Remove(ModEntity)
                SearchResult?.Remove(ModEntity)
                ModItems.Remove(ModEntity.EnabledName)
                Dim IndexOfUi As Integer = PanList.Children.IndexOf(PanList.Children.OfType(Of MyLocalModItem).FirstOrDefault(Function(i) i.Entry.Equals(ModEntity)))
                If IndexOfUi >= 0 Then PanList.Children.RemoveAt(IndexOfUi)
            Next
            RefreshBars()
            If Not IsSuccessful Then
                Hint("由于文件被占用，Mod 删除失败，请尝试关闭正在运行的游戏后再试！", HintType.Red)
                ReloadModList(True)
            ElseIf PanList.Children.Count = 0 Then
                ReloadModList(True) '删除了全部文件
            Else
                RefreshBars()
            End If
            '显示结果提示
            If Not IsSuccessful Then Return
            If ModList.IsSingle Then
                Hint($"已删除 {ModList.Single.File.Name}！", HintType.Green)
            Else
                Hint($"已删除 {ModList.Count} 个文件！", HintType.Green)
            End If
        Catch ex As OperationCanceledException
            Logger.Warn(ex, "删除 Mod 被主动取消")
            ReloadModList(True)
        Catch ex As Exception
            Logger.Error(ex, "删除 Mod 出现未知错误")
            ReloadModList(True)
        End Try
        LoaderRun(LoaderFolderRunType.UpdateOnly)
    End Sub

    '取消选择
    Private Sub BtnSelectCancel_Click() Handles BtnSelectCancel.Click
        ChangeAllSelected(False)
    End Sub

#End Region

#Region "单个 Mod 项"

    '详情
    Public Sub Info_Click(sender As Object, e As EventArgs)
        Try

            Dim ModEntry As LocalResourceFile = CType(If(TypeOf sender Is MyIconButton, sender.Tag, sender), MyLocalModItem).Entry
            'Mod 分类加载了联网信息时可直接跳转到资源详情页
            If Category = ResourceCategory.Mods AndAlso ModEntry.Project IsNot Nothing Then
                '跳转到 Mod 下载页面
                FrmMain.PageChange(New FormMain.PageStackData With {.Page = FormMain.PageType.ResourceDetail,
                    .Additional = {ModEntry.Project, New List(Of String), PageInstanceLeft.Instance.Version.VanillaName, PageInstanceLeft.Instance.Version.ModLoaders, ResourceTypes.Mod}})
                Return
            End If
            '本地文件详情
            Dim ContentLines As New List(Of String)
            If Category <> ResourceCategory.Mods Then ContentLines.Add("类型：" & GetCategoryDisplayName(Category))
            If ModEntry.Description IsNot Nothing Then ContentLines.Add(ModEntry.Description & vbCrLf)
            ContentLines.Add("文件：" & ModEntry.File.Name & "（" & StringUtils.FormatByteSize(ModEntry.File.Length) & "）")
            Try
                ContentLines.Add("修改时间：" & ModEntry.File.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss"))
            Catch
            End Try
            If Category <> ResourceCategory.CrashLog Then
                ContentLines.Add("状态：" & If(ModEntry.IsEnabled, "已启用", "已禁用"))
            End If
            If ModEntry.Version IsNot Nothing Then ContentLines.Add("版本：" & ModEntry.Version)
            If Category <> ResourceCategory.Mods Then
                Dim BtnText As String = If(Category = ResourceCategory.CrashLog, "打开日志", "打开文件位置")
                If MyMsgBox(ContentLines.Join(vbCrLf), ModEntry.Display, BtnText, "返回") = 1 Then
                    If Category = ResourceCategory.CrashLog Then
                        OpenExplorer(ModEntry.File.FullName)
                    Else
                        OpenExplorer(ModEntry.File.FullName)
                    End If
                End If
                Return
            End If
            'Mod 的百科搜索链接
            Dim DebugInfo As New List(Of String)
            If DebugInfo.Any Then
                ContentLines.Add("")
                ContentLines.AddRange(DebugInfo)
            End If
            Dim ModOriginalName As String = ModEntry.Display.Replace(" ", "+")
            Dim ModSearchName As String = ModOriginalName.Substring(0, 1)
            For i = 1 To ModOriginalName.Count - 1
                Dim IsLastLower As Boolean = ModOriginalName(i - 1).ToString.Lower.Equals(ModOriginalName(i - 1).ToString)
                Dim IsCurrentLower As Boolean = ModOriginalName(i).ToString.Lower.Equals(ModOriginalName(i).ToString)
                If IsLastLower AndAlso Not IsCurrentLower Then
                    '上一个字母为小写，这一个字母为大写
                    ModSearchName += "+"
                End If
                ModSearchName += ModOriginalName(i)
            Next
            ModSearchName = ModSearchName.Replace("++", "+").Replace("pti+Fine", "ptiFine")
            If MyMsgBox(ContentLines.Join(vbCrLf), ModEntry.Display, "百科搜索", "返回") = 1 Then
                OpenWebsite("https://www.mcmod.cn/s?key=" & ModSearchName & "&site=all&filter=0")
            End If
        Catch ex As Exception
            Logger.Error(ex, "获取资源详情失败")
        End Try
    End Sub
    '打开文件所在的位置
    Public Sub Open_Click(sender As MyIconButton, e As EventArgs)
        Try
            Dim ListItem As MyLocalModItem = sender.Tag
            OpenExplorer(ListItem.Entry.File.FullName)
        Catch ex As Exception
            Logger.Error(ex, "打开 Mod 文件位置失败")
        End Try
    End Sub
    '删除
    Public Sub Delete_Click(sender As MyIconButton, e As EventArgs)
        Dim ListItem As MyLocalModItem = sender.Tag
        DeleteMods({ListItem.Entry})
    End Sub
    '启用 / 禁用
    Public Sub ED_Click(sender As MyIconButton, e As EventArgs)
        If Category = ResourceCategory.CrashLog Then Return
        Dim ListItem As MyLocalModItem = sender.Tag
        EDMods({ListItem.Entry}, Not ListItem.Entry.IsEnabled)
    End Sub

#End Region

#Region "搜索"

    Public ReadOnly Property IsSearching As Boolean
        Get
            Return Not String.IsNullOrWhiteSpace(SearchBox.Text)
        End Get
    End Property
    Private SearchResult As List(Of LocalResourceFile)
    Public Sub SearchRun() Handles SearchBox.TextChanged
        If IsSearching Then
            Dim Output = LocalResourceLoader.Output
            If Output Is Nothing Then
                SearchResult = New List(Of LocalResourceFile)
                RefreshUI()
                Return
            End If
            '构造请求
            Dim QueryList As New List(Of SearchEntry(Of LocalResourceFile))
            For Each Entry As LocalResourceFile In Output
                Dim SearchSources As New List(Of SearchSource)
                SearchSources.Add(New SearchSource(Entry.Display, 1))
                SearchSources.Add(New SearchSource(Entry.File.Name, 1))
                If Entry.Version IsNot Nothing Then
                    SearchSources.Add(New SearchSource(Entry.Version, 0.2))
                End If
                If Entry.Description IsNot Nothing AndAlso Entry.Description <> "" Then
                    SearchSources.Add(New SearchSource(Entry.Description, 0.4))
                End If
                If Category = ResourceCategory.Mods AndAlso Entry.Project IsNot Nothing Then
                    If Entry.Project.RawName <> Entry.Display Then SearchSources.Add(New SearchSource(Entry.Project.RawName, 1))
                    If Entry.Project.TranslatedName <> Entry.Project.RawName Then SearchSources.Add(New SearchSource(Entry.Project.TranslatedName, 1))
                    If Entry.Project.Description <> Entry.Description Then SearchSources.Add(New SearchSource(Entry.Project.Description, 0.4))
                    SearchSources.Add(New SearchSource(String.Join("", Entry.Project.Tags), 0.2))
                End If
                QueryList.Add(New SearchEntry(Of LocalResourceFile) With {.Item = Entry, .SearchSource = SearchSources})
            Next
            '进行搜索
            SearchResult = Search(QueryList, SearchBox.Text, MaxBlurCount:=6, MinBlurSimilarity:=0.35).Select(Function(r) r.Item).ToList
        End If
        RefreshUI()
    End Sub

#End Region

End Class
