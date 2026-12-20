Imports System.IO
Imports System.Windows.Controls
Imports System.Windows.Media
Imports System.Windows.Media.Imaging

''' <summary>
''' 插件管理页：只负责添加 / 删除插件，显示插件启用或禁用状态、图标、插件名、插件介绍，以及底部免责声明。
''' 插件自己的功能页面在左侧边栏「插件」分类下（PagePluginHost）。
''' </summary>
Public Class PagePlugins

    Private Sub PagePlugins_Loaded(sender As Object, e As RoutedEventArgs) Handles Me.Loaded
        PanBack.ScrollToHome()
        AddHandler ModPluginManager.PluginListChanged, AddressOf PluginListChangedHandler
        RefreshPluginList()
    End Sub

    Private Sub PagePlugins_Unloaded(sender As Object, e As RoutedEventArgs) Handles Me.Unloaded
        RemoveHandler ModPluginManager.PluginListChanged, AddressOf PluginListChangedHandler
    End Sub

    Private Sub PluginListChangedHandler(sender As Object, e As EventArgs)
        RunInUi(Sub() RefreshPluginList(), False)
    End Sub

    Private Shared Function MakeText(Text As String, Size As Double, Optional Opacity As Double = 1, Optional Bold As Boolean = False, Optional Wrap As Boolean = True) As TextBlock
        Return New TextBlock With {
            .Text = Text, .FontSize = Size, .Opacity = Opacity, .FontWeight = If(Bold, FontWeights.Bold, FontWeights.Normal),
            .TextWrapping = If(Wrap, TextWrapping.Wrap, TextWrapping.NoWrap)
        }
    End Function

    Private Shared Function LoadIconSource(Path As String) As ImageSource
        Try
            If Not String.IsNullOrEmpty(Path) AndAlso IO.File.Exists(Path) Then
                Dim bmp As New BitmapImage()
                bmp.BeginInit()
                bmp.CacheOption = BitmapCacheOption.OnLoad
                bmp.UriSource = New Uri(Path, UriKind.Absolute)
                bmp.DecodePixelWidth = 96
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

    Private Sub RefreshPluginList()
        PanPluginList.Children.Clear()
        Dim list = ModPluginManager.PluginList.ToList()
        Dim okCount = list.Where(Function(p) p.LoadError = "" AndAlso p.Enabled).Count()
        TxtPluginCount.Text = $"共 {list.Count} 个插件，其中 {okCount} 个已启用（已启用的插件显示在左侧「插件」分类下）。插件目录：{ModPluginManager.PluginsRoot()}"

        For Each p In list
            PanPluginList.Children.Add(BuildPluginRow(p))
        Next

        If list.Count = 0 Then
            PanPluginList.Children.Add(MakeText("还没有插件。把你的插件压缩包（.zip / .7z / .rar）拖进窗口即可安装。", 12.5, 0.6))
        End If
    End Sub

    Private Function BuildPluginRow(p As LoadedPluginEntry) As FrameworkElement
        Dim row As New Border With {
            .BorderThickness = New Thickness(1), .CornerRadius = New CornerRadius(5),
            .BorderBrush = New SolidColorBrush(Color.FromArgb(40, 128, 128, 128)),
            .Padding = New Thickness(12, 10, 12, 10), .Margin = New Thickness(0, 0, 0, 10)
        }
        Dim grid As New Grid()
        grid.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(54)})
        grid.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(1, GridUnitType.Star)})
        grid.ColumnDefinitions.Add(New ColumnDefinition With {.Width = GridLength.Auto})

        '图标（没有 icon.png 时使用 PCL 图标）
        Dim iconBorder As New Border With {
            .Width = 44, .Height = 44, .CornerRadius = New CornerRadius(6),
            .Background = New SolidColorBrush(Color.FromArgb(24, 128, 128, 128)),
            .VerticalAlignment = VerticalAlignment.Center, .Margin = New Thickness(0, 0, 10, 0),
            .HorizontalAlignment = HorizontalAlignment.Left
        }
        Dim img As New Image With {
            .Width = 32, .Height = 32, .Stretch = Stretch.Uniform,
            .Source = LoadIconSource(p.IconPath),
            .HorizontalAlignment = HorizontalAlignment.Center, .VerticalAlignment = VerticalAlignment.Center
        }
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality)
        iconBorder.Child = img
        Grid.SetColumn(iconBorder, 0)
        grid.Children.Add(iconBorder)

        '插件名 + 插件介绍
        Dim info As New StackPanel With {.VerticalAlignment = VerticalAlignment.Center}
        Dim namePanel As New StackPanel With {.Orientation = Orientation.Horizontal}
        namePanel.Children.Add(MakeText(p.Name, 14.5, 1, True, False))
        If p.IsBuiltIn Then
            Dim badge As New Border With {
                .Background = New SolidColorBrush(Color.FromArgb(34, 128, 128, 128)),
                .CornerRadius = New CornerRadius(3), .Padding = New Thickness(5, 1, 5, 1),
                .Margin = New Thickness(8, 0, 0, 0), .VerticalAlignment = VerticalAlignment.Center
            }
            badge.Child = MakeText("内置", 10.5, 0.65, False, False)
            namePanel.Children.Add(badge)
        End If
        info.Children.Add(namePanel)
        If Not String.IsNullOrEmpty(p.Description) Then
            Dim desc = MakeText(p.Description, 12, 0.68)
            desc.Margin = New Thickness(0, 3, 0, 0)
            info.Children.Add(desc)
        End If
        If p.LoadError <> "" Then
            Dim err = MakeText("加载失败：" & p.LoadError, 12, 1, False, True)
            err.Foreground = Brushes.Firebrick
            err.Margin = New Thickness(0, 3, 0, 0)
            info.Children.Add(err)
        End If
        Grid.SetColumn(info, 1)
        grid.Children.Add(info)

        '启用 / 禁用 + 删除
        Dim ops As New StackPanel With {.Orientation = Orientation.Horizontal, .VerticalAlignment = VerticalAlignment.Center}
        Dim enableCb As New CheckBox With {
            .Content = "启用", .IsChecked = (p.Enabled AndAlso p.LoadError = ""),
            .VerticalAlignment = VerticalAlignment.Center, .Margin = New Thickness(8, 0, 4, 0),
            .ToolTip = "勾选启用插件（启用后显示在左侧「插件」分类下）；取消勾选禁用插件"
        }
        Dim pid = p.Id
        AddHandler enableCb.Click, Sub(s, ev)
                                       Dim want As Boolean = enableCb.IsChecked.GetValueOrDefault()
                                       RunInUi(Sub() ModPluginManager.SetPluginEnabled(pid, want))
                                   End Sub
        ops.Children.Add(enableCb)
        If Not p.IsBuiltIn Then
            Dim delBtn As New Button With {
                .Content = "删除", .Padding = New Thickness(10, 2, 10, 2),
                .Margin = New Thickness(6, 0, 0, 0), .VerticalAlignment = VerticalAlignment.Center
            }
            AddHandler delBtn.Click, Sub(s, ev)
                                         If MyMsgBox($"确定要删除插件「{p.Name}」吗？插件文件夹也会一起被删除。", "删除插件", "删除", "取消") = 1 Then
                                             ModPluginManager.RemovePlugin(pid)
                                         End If
                                     End Sub
            ops.Children.Add(delBtn)
        End If
        Grid.SetColumn(ops, 2)
        grid.Children.Add(ops)

        row.Child = grid
        Return row
    End Function

    Private Sub BtnInstallPlugin_Click(sender As Object, e As MouseButtonEventArgs)
        Dim files = Dialogs.SelectFile("选择插件压缩包（可多选 .zip / .7z / .rar）", True, ModPluginManager.PluginsRoot(), "插件压缩包(*.zip;*.7z;*.rar)|*.zip;*.7z;*.rar")
        If files Is Nothing OrElse files.Count = 0 Then Return
        ModPluginManager.InstallFilesFromUi(files)
    End Sub

    Private Sub BtnPluginTemplate_Click(sender As Object, e As MouseButtonEventArgs)
        Try
            Dim dir = ModPluginManager.GenerateTemplate()
            Hint("已生成插件制作模板：" & dir, HintType.Green)
            Process.Start("explorer.exe", """" & dir.TrimEnd("\"c) & """")
        Catch ex As Exception
            Logger.Error(ex, "生成插件模板失败")
            MyMsgBox("生成插件模板失败：" & ex.Message, "插件制作模板", "知道了", IsWarn:=True)
        End Try
    End Sub

    Private Sub BtnOpenPluginDir_Click(sender As Object, e As MouseButtonEventArgs)
        Try
            Directory.CreateDirectory(ModPluginManager.PluginsRoot())
            Process.Start("explorer.exe", """" & ModPluginManager.PluginsRoot().TrimEnd("\"c) & """")
        Catch ex As Exception
            Logger.Warn(ex, "打开插件文件夹失败")
        End Try
    End Sub

    Private Sub BtnReloadPlugins_Click(sender As Object, e As MouseButtonEventArgs)
        ModPluginManager.RefreshExternalPlugins()
        RefreshPluginList()
        Hint("插件列表已刷新")
    End Sub

End Class