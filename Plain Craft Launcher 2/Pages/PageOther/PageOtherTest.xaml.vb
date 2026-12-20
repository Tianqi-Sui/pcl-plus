Imports System.IO

Public Class PageOtherTest

    Private _dlTask As MultiDownloadTask
    Private _jmJob As JmDownloadJob

    Private Sub PageOtherTest_Loaded(sender As Object, e As RoutedEventArgs) Handles Me.Loaded
        Try
            If String.IsNullOrWhiteSpace(TxtDlPath.Text) Then TxtDlPath.Text = Paths.Base & "PCL\Downloads\"
            If String.IsNullOrWhiteSpace(TxtJmPath.Text) Then TxtJmPath.Text = Paths.Base & "PCL\JMDownload\"
        Catch
        End Try
    End Sub

    Private Sub PageOtherTest_Unloaded(sender As Object, e As RoutedEventArgs) Handles Me.Unloaded
        Try
            _dlTask?.Cancel()
        Catch
        End Try
        Try
            _jmJob?.Cancel()
        Catch
        End Try
    End Sub

#Region "多线程下载"

    Private Sub BtnDlPath_Click(sender As Object, e As MouseButtonEventArgs)
        Dim folder = Dialogs.SelectFolder("选择保存文件夹", False, TxtDlPath.Text).FirstOrDefault()
        If Not String.IsNullOrEmpty(folder) Then TxtDlPath.Text = folder
    End Sub

    Private Sub BtnDlStart_Click(sender As Object, e As MouseButtonEventArgs)
        If _dlTask IsNot Nothing AndAlso _dlTask.IsRunning Then Return
        Dim url = If(TxtDlUrl.Text, "").Trim()
        If url = "" OrElse Not (url.StartsWithF("http://") OrElse url.StartsWithF("https://")) Then
            Hint("请输入以 http:// 或 https:// 开头的下载地址", HintType.Red)
            Return
        End If
        Dim folder = If(TxtDlPath.Text, "").Trim()
        If folder = "" Then folder = Paths.Base & "PCL\Downloads\"
        Dim fileName = "download.bin"
        Try
            Dim u As New Uri(url)
            Dim seg = u.AbsolutePath.TrimEnd("/"c).Split("/"c).Last()
            If seg <> "" Then fileName = Uri.UnescapeDataString(seg)
            If fileName.Contains(":") OrElse fileName.IndexOfAny(IO.Path.GetInvalidFileNameChars()) >= 0 Then fileName = "download.bin"
        Catch
        End Try
        Dim threads As Integer = 8
        Integer.TryParse(If(TxtDlThreads.Text, "").Trim(), threads)
        threads = Math.Max(1, Math.Min(16, threads))
        Try
            Directory.CreateDirectory(folder)
        Catch ex As Exception
            Hint("无法创建保存目录：" & ex.Message, HintType.Red)
            Return
        End Try
        Dim task As New MultiDownloadTask With {
            .Url = url, .DestPath = IO.Path.Combine(folder, fileName), .Threads = threads
        }
        _dlTask = task
        AddHandler task.Updated, Sub() RunInUi(Sub() UpdateDlUi(task))
        BtnDlStart.IsEnabled = False
        BtnDlCancel.IsEnabled = True
        BarDl.Value = 0
        TxtDlStatus.Text = "准备下载…"
        task.Start()
    End Sub

    Private Sub UpdateDlUi(task As MultiDownloadTask)
        If task IsNot _dlTask Then Return
        BarDl.Value = task.Progress
        TxtDlStatus.Text = task.StatusText
        BtnDlStart.IsEnabled = Not task.IsRunning
        BtnDlCancel.IsEnabled = task.IsRunning
        If Not task.IsRunning AndAlso task.IsDone AndAlso task.ErrorText = "" Then
            Hint("多线程下载完成：" & IO.Path.GetFileName(task.DestPath), HintType.Green)
        End If
    End Sub

    Private Sub BtnDlCancel_Click(sender As Object, e As MouseButtonEventArgs)
        _dlTask?.Cancel()
    End Sub

    Private Sub BtnDlOpen_Click(sender As Object, e As MouseButtonEventArgs)
        Try
            Dim folder = If(TxtDlPath.Text, "").Trim()
            If folder = "" Then folder = Paths.Base & "PCL\Downloads\"
            Directory.CreateDirectory(folder)
            Process.Start("explorer.exe", """" & folder.TrimEnd("\"c) & """")
        Catch ex As Exception
            Logger.Warn(ex, "打开下载目录失败")
        End Try
    End Sub

#End Region

#Region "JM 漫画下载器"

    Private Sub BtnJmPath_Click(sender As Object, e As MouseButtonEventArgs)
        Dim folder = Dialogs.SelectFolder("选择漫画保存文件夹", False, TxtJmPath.Text).FirstOrDefault()
        If Not String.IsNullOrEmpty(folder) Then TxtJmPath.Text = folder
    End Sub

    Private Sub BtnJmStart_Click(sender As Object, e As MouseButtonEventArgs)
        If _jmJob IsNot Nothing AndAlso _jmJob.IsRunning Then Return
        Dim jmId = If(TxtJmId.Text, "").Trim()
        Dim m = System.Text.RegularExpressions.Regex.Match(jmId, "\d{2,}")
        If Not m.Success Then
            Hint("请输入 JM 号（纯数字，例如 350234）", HintType.Red)
            Return
        End If
        jmId = m.Value
        Dim folder = If(TxtJmPath.Text, "").Trim()
        If folder = "" Then folder = Paths.Base & "PCL\JMDownload\"
        Dim threads As Integer = 8
        Integer.TryParse(If(TxtJmThreads.Text, "").Trim(), threads)
        threads = Math.Max(1, Math.Min(16, threads))
        Dim job As New JmDownloadJob With {.JmId = jmId, .SaveRoot = folder, .Threads = threads}
        _jmJob = job
        AddHandler job.Updated, Sub() RunInUi(Sub() UpdateJmUi(job))
        BtnJmStart.IsEnabled = False
        BtnJmCancel.IsEnabled = True
        BarJm.Value = 0
        TxtJmStatus.Text = "准备下载…"
        job.Start()
    End Sub

    Private Sub UpdateJmUi(job As JmDownloadJob)
        If job IsNot _jmJob Then Return
        BarJm.Value = job.Progress
        TxtJmStatus.Text = job.StatusText
        BtnJmStart.IsEnabled = Not job.IsRunning
        BtnJmCancel.IsEnabled = job.IsRunning
    End Sub

    Private Sub BtnJmCancel_Click(sender As Object, e As MouseButtonEventArgs)
        _jmJob?.Cancel()
    End Sub

    Private Sub BtnJmOpen_Click(sender As Object, e As MouseButtonEventArgs)
        Try
            Dim folder = If(TxtJmPath.Text, "").Trim()
            If folder = "" Then folder = Paths.Base & "PCL\JMDownload\"
            Directory.CreateDirectory(folder)
            Process.Start("explorer.exe", """" & folder.TrimEnd("\"c) & """")
        Catch ex As Exception
            Logger.Warn(ex, "打开漫画目录失败")
        End Try
    End Sub

#End Region

    '==== 保留原来的公开方法（其他页面可能调用）====

    Public Shared Sub StartCustomDownload(Url As String, FileName As String, Optional Folder As String = Nothing)
        If Folder = Nothing Then Folder = Paths.Base & "PCL\Downloads\"
        Try
            Directory.CreateDirectory(Folder)
            Dim task As New MultiDownloadTask With {.Url = Url, .DestPath = IO.Path.Combine(Folder, FileName), .Threads = 8}
            task.Start()
            Hint("已开始多线程下载：" & FileName)
        Catch ex As Exception
            Logger.Warn(ex, "启动多线程下载失败")
        End Try
    End Sub

    Public Shared Sub Jrrp()
        Hint("百宝箱：抽签功能未启用")
    End Sub

    Public Shared Sub RubbishClear()
        Hint("百宝箱：垃圾清理功能未启用")
    End Sub

    Public Shared Sub MemoryOptimize(ShowHint As Boolean)
        MemoryOptimizeInternal(ShowHint)
    End Sub

    Public Shared Sub MemoryOptimizeInternal(ShowHint As Boolean)
        Try
            GC.Collect()
            GC.WaitForPendingFinalizers()
            If ShowHint Then Hint("已执行内存优化", HintType.Green)
        Catch
        End Try
    End Sub

    Public Shared Function GetRandomCave() As String
        Return "今天也要开开心心玩游戏！"
    End Function

    Public Shared Function GetRandomHint() As String
        Return "今天也要开开心心玩游戏！"
    End Function

    Public Shared Function GetRandomPresetHint() As String
        Return "今天也要开开心心玩游戏！"
    End Function

End Class