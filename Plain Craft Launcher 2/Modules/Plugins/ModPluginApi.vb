''' <summary>PCL+ 插件系统中的 URL 重写（接口 / 下载地址优化）规则。</summary>
Friend Class PluginMirrorEntry
    Public PluginId As String
    Public Id As String
    Public MatchPrefix As String
    Public ReplaceWith As String
    Public [Default] As Boolean
End Class

''' <summary>已安装的插件：来自 PCL\Plugins\插件ID 文件夹（或内置插件）。</summary>
Friend Class LoadedPluginEntry
    ''' <summary>插件唯一 ID（压缩包 / 文件夹名）。</summary>
    Public Id As String
    ''' <summary>插件文件夹完整路径（内置插件为空）。</summary>
    Public Dir As String
    Public IsBuiltIn As Boolean
    ''' <summary>插件名（来自 set.json）。</summary>
    Public Name As String = ""
    ''' <summary>插件介绍（来自 set.json）。</summary>
    Public Description As String = ""
    ''' <summary>icon.png 绝对路径；为空时界面使用 PCL 图标。</summary>
    Public IconPath As String = ""
    ''' <summary>Custom.xaml 的内容（插件页面）。</summary>
    Public XamlText As String = ""
    Public Enabled As Boolean = True
    Public LoadError As String = ""
End Class