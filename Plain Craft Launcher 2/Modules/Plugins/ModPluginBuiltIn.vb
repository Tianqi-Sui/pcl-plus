''' <summary>
''' 内置插件：PCL+ 增强套件、Clash 网络管家。
''' 它们的插件页面同样由 Custom.xaml（和外部插件完全相同的 Tag 指令格式）定义，用来展示插件系统的全部能力。
''' </summary>
Friend Module ModPluginBuiltIn

    Friend Function CreateBuiltInEntries() As List(Of LoadedPluginEntry)
        Return New List(Of LoadedPluginEntry) From {
            New LoadedPluginEntry With {
                .Id = "PlusKit", .IsBuiltIn = True, .Name = "PCL+ 增强套件",
                .Description = "内置优化开关（自动内存优化、正版登录跳过证书验证）与可开关的接口/下载地址优化（gh-proxy、BMCLAPI 镜像），以及本地工具目录。",
                .XamlText = PlusKitXaml
            },
            New LoadedPluginEntry With {
                .Id = "ClashAgent", .IsBuiltIn = True, .Name = "Clash 网络管家",
                .Description = "仿 Clash Verge：开启/关闭 VPN（mihomo 核心 + 系统代理）、切换 Clash Verge 订阅与自定义订阅、选择节点、监控节点延迟。",
                .XamlText = ClashXaml
            }
        }
    End Function

    '================ PCL+ 增强套件页面 ================

    Private Const PlusKitXaml As String = "<StackPanel xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation"">
  <TextBlock Text=""优化功能"" FontSize=""14"" FontWeight=""Bold"" Margin=""0,0,0,2""/>
  <TextBlock Text=""勾选即写入启动器设置，开关状态会一直保存。"" FontSize=""12"" Opacity=""0.6"" Margin=""0,0,0,8"" TextWrapping=""Wrap""/>
  <CheckBox Content=""启动游戏时自动优化内存分配（对应设置里的 自动内存优化）"" Tag=""setting|LaunchArgumentRam|true|false"" Margin=""0,2,0,2""/>
  <CheckBox Content=""正版登录跳过 SSL 证书验证（ToolDownloadCert=False，解决部分环境下登录报未能建立信任关系）"" Tag=""setting|ToolDownloadCert|false|true"" Margin=""0,2,0,2""/>
  <TextBlock Text=""接口 / 下载地址优化（可开关的 URL 重写规则，对启动器的网络请求生效）"" FontSize=""14"" FontWeight=""Bold"" Margin=""0,14,0,2""/>
  <CheckBox Content=""GitHub Raw 走 gh-proxy 加速（raw.githubusercontent.com → gh-proxy.com）"" Tag=""mirror|gh_proxy_raw|https://raw.githubusercontent.com/|https://gh-proxy.com/https://raw.githubusercontent.com/|false"" Margin=""0,2,0,2""/>
  <CheckBox Content=""GitHub 下载走 gh-proxy 加速（github.com → gh-proxy.com）"" Tag=""mirror|gh_proxy_github|https://github.com/|https://gh-proxy.com/https://github.com/|false"" Margin=""0,2,0,2""/>
  <CheckBox Content=""MC 版本元数据走 BMCLAPI 镜像（launchermeta.mojang.com）"" Tag=""mirror|bmclapi_meta|https://launchermeta.mojang.com/|https://bmclapi2.bangbang93.com/|false"" Margin=""0,2,0,2""/>
  <CheckBox Content=""MC 版本清单走 BMCLAPI 镜像（piston-meta.mojang.com）"" Tag=""mirror|bmclapi_meta2|https://piston-meta.mojang.com/|https://bmclapi2.bangbang93.com/|false"" Margin=""0,2,0,2""/>
  <CheckBox Content=""MC 客户端/服务端文件走 BMCLAPI 镜像（piston-data.mojang.com）"" Tag=""mirror|bmclapi_data|https://piston-data.mojang.com/|https://bmclapi2.bangbang93.com/|false"" Margin=""0,2,0,2""/>
  <CheckBox Content=""MC 依赖库走 BMCLAPI 镜像（libraries.minecraft.net）"" Tag=""mirror|bmclapi_lib|https://libraries.minecraft.net/|https://bmclapi2.bangbang93.com/maven/|false"" Margin=""0,2,0,2""/>
  <CheckBox Content=""MC 资源文件走 BMCLAPI 镜像（resources.download.minecraft.net）"" Tag=""mirror|bmclapi_assets|https://resources.download.minecraft.net/|https://bmclapi2.bangbang93.com/assets/|false"" Margin=""0,2,0,2""/>
  <TextBlock Text=""本地工具目录"" FontSize=""14"" FontWeight=""Bold"" Margin=""0,14,0,2""/>
  <TextBlock Text=""把脚本 / 程序（.bat / .ps1 / .exe）放进 PCL\Plugins\data\PlusKit\tools，点下面的按钮即可打开目录。"" FontSize=""12"" Opacity=""0.65"" TextWrapping=""Wrap"" Margin=""0,0,0,6""/>
  <Button Content=""打开本地工具目录"" Tag=""open|tools"" Padding=""12,4"" HorizontalAlignment=""Left"" MinHeight=""28""/>
</StackPanel>"

    '================ Clash 网络管家页面 ================

    Private Const ClashXaml As String = "<StackPanel xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation"">
  <TextBlock Name=""Info"" Text="""" FontSize=""12.5"" Opacity=""0.8"" TextWrapping=""Wrap"" Margin=""0,0,0,10""/>
  <CheckBox Content=""开启 VPN（启动 mihomo 核心并设置系统代理 127.0.0.1:17897）"" Tag=""clash|vpn"" Margin=""0,2,0,2""/>
  <TextBlock Text=""开启时使用 Clash Verge 自带的 verge-mihomo.exe 核心和下面的订阅配置，监听 17897 端口并设置系统代理；关闭时恢复系统代理并结束由 PCL+ 启动的核心。不会修改 Clash Verge 自己的配置文件。"" FontSize=""12"" Opacity=""0.6"" TextWrapping=""Wrap"" Margin=""0,2,0,10""/>
  <TextBlock Text=""订阅（兼容 Clash Verge 的订阅列表）"" FontSize=""13"" FontWeight=""Bold"" Margin=""0,4,0,6""/>
  <Grid Margin=""0,0,0,6"">
    <Grid.ColumnDefinitions>
      <ColumnDefinition Width=""*""/>
      <ColumnDefinition Width=""Auto""/>
      <ColumnDefinition Width=""Auto""/>
    </Grid.ColumnDefinitions>
    <ComboBox Name=""SubList"" Height=""30"" VerticalContentAlignment=""Center""/>
    <Button Content=""应用所选订阅"" Tag=""clash|apply_sub"" Grid.Column=""1"" Width=""110"" Height=""30"" Margin=""8,0,0,0""/>
    <Button Content=""刷新列表"" Tag=""clash|refresh_subs"" Grid.Column=""2"" Width=""84"" Height=""30"" Margin=""8,0,0,0""/>
  </Grid>
  <TextBlock Text=""自定义订阅：上面输入框填订阅地址（https://… 的 Clash 订阅链接），右边填名称（可留空）"" FontSize=""12"" Opacity=""0.55"" TextWrapping=""Wrap"" Margin=""0,0,0,4""/>
  <Grid Margin=""0,0,0,10"">
    <Grid.ColumnDefinitions>
      <ColumnDefinition Width=""*""/>
      <ColumnDefinition Width=""140""/>
      <ColumnDefinition Width=""Auto""/>
      <ColumnDefinition Width=""Auto""/>
    </Grid.ColumnDefinitions>
    <TextBox Name=""SubUrl"" Height=""30"" VerticalContentAlignment=""Center"" Margin=""0,0,8,0"" ToolTip=""订阅地址（https://...，Clash Verge 订阅链接）""/>
    <TextBox Name=""SubName"" Grid.Column=""1"" Height=""30"" VerticalContentAlignment=""Center"" Margin=""0,0,8,0"" ToolTip=""订阅名称（可留空）""/>
    <Button Content=""添加订阅"" Tag=""clash|add_sub"" Grid.Column=""2"" Width=""90"" Height=""30""/>
    <Button Content=""删除所选(自定义)"" Tag=""clash|del_sub"" Grid.Column=""3"" Width=""130"" Height=""30"" Margin=""8,0,0,0""/>
  </Grid>
  <TextBlock Text=""节点（需要先开启 VPN）"" FontSize=""13"" FontWeight=""Bold"" Margin=""0,4,0,6""/>
  <Grid Margin=""0,0,0,10"">
    <Grid.ColumnDefinitions>
      <ColumnDefinition Width=""150""/>
      <ColumnDefinition Width=""*""/>
      <ColumnDefinition Width=""Auto""/>
      <ColumnDefinition Width=""Auto""/>
    </Grid.ColumnDefinitions>
    <ComboBox Name=""GroupList"" Height=""30"" VerticalContentAlignment=""Center"" Margin=""0,0,8,0""/>
    <ComboBox Name=""NodeList"" Grid.Column=""1"" Height=""30"" VerticalContentAlignment=""Center"" Margin=""0,0,8,0""/>
    <Button Content=""切换节点"" Tag=""clash|select_node"" Grid.Column=""2"" Width=""90"" Height=""30""/>
    <Button Content=""刷新节点"" Tag=""clash|refresh_nodes"" Grid.Column=""3"" Width=""90"" Height=""30"" Margin=""8,0,0,0""/>
  </Grid>
  <StackPanel Orientation=""Horizontal"">
    <Button Content=""测试节点延迟"" Tag=""clash|test_delay"" Width=""120"" Height=""30""/>
    <TextBlock Name=""DelaySummary"" FontSize=""12"" Opacity=""0.7"" VerticalAlignment=""Center"" Margin=""10,0,0,0"" Text="""" TextWrapping=""Wrap""/>
  </StackPanel>
  <TextBlock Name=""DelayList"" FontSize=""12"" Opacity=""0.8"" TextWrapping=""Wrap"" Margin=""0,8,0,0""/>
</StackPanel>"

End Module