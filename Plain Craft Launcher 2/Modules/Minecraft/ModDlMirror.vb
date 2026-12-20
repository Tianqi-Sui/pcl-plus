Imports System.Net.Http
Imports System.Diagnostics

''' <summary>
''' 下载源（镜像）管理：自动测速挑选最快的版本列表来源。
''' ToolDownloadVersion：0 = 镜像优先，1 = 自动（官方优先），2 = 仅官方。
''' </summary>
Public Module ModDlMirror

    ''' <summary>BMCLAPI 镜像根地址。</summary>
    Public Const Bmclapi As String = "https://bmclapi2.bangbang93.com"
    ''' <summary>官方版本清单地址。</summary>
    Public Const OfficialManifest As String = "https://launchermeta.mojang.com/mc/game/version_manifest.json"

    Private _probed As Boolean
    Private _mirrorMs As Long = -1
    Private _officialMs As Long = -1

    Public ReadOnly Property MirrorLatency As Long
        Get
            Return _mirrorMs
        End Get
    End Property

    Public ReadOnly Property OfficialLatency As Long
        Get
            Return _officialMs
        End Get
    End Property

    Private Function TestUrl(url As String) As Long
        Dim sw = Stopwatch.StartNew()
        Try
            Using client As New HttpClient()
                client.Timeout = TimeSpan.FromSeconds(5)
                client.DefaultRequestHeaders.Add("User-Agent", "PCL2")
                Dim resp = client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead).Result
                If Not resp.IsSuccessStatusCode Then Return -1
                Return sw.ElapsedMilliseconds
            End Using
        Catch
            Return -1
        End Try
    End Function

    ''' <summary>测速镜像与官方源，返回是否镜像可用。</summary>
    Public Function Probe(Optional force As Boolean = False) As Boolean
        If _probed AndAlso Not force Then Return _mirrorMs >= 0
        Dim t1 = Task.Run(Function() TestUrl(Bmclapi & "/mc/game/version_manifest.json"))
        Dim t2 = Task.Run(Function() TestUrl(OfficialManifest))
        Task.WaitAll(t1, t2)
        _mirrorMs = t1.Result
        _officialMs = t2.Result
        _probed = True
        Return _mirrorMs >= 0
    End Function

    Public ReadOnly Property StateText As String
        Get
            If Not _probed Then Return "尚未测速"
            Dim m = If(_mirrorMs >= 0, $"{_mirrorMs}ms", "不可用")
            Dim o = If(_officialMs >= 0, $"{_officialMs}ms", "不可用")
            Return $"镜像 {m}｜官方 {o}"
        End Get
    End Property

    ''' <summary>按测速结果自动选择来源（镜像明显更快就用镜像）。</summary>
    Public Sub ApplyRecommended()
        If _mirrorMs >= 0 AndAlso (_officialMs < 0 OrElse _mirrorMs <= _officialMs * 1.2) Then
            Settings.Set("ToolDownloadVersion", 0)
        Else
            Settings.Set("ToolDownloadVersion", 1)
        End If
    End Sub

End Module