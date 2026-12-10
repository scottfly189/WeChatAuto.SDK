using System.Collections.Generic;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using WeAutoCommon.Utils;
using System;
using System.Linq;
using WeChatAuto.Utils;
using FlaUI.Core.Tools;
using WeChatAuto.Services;
using Microsoft.Extensions.DependencyInjection;
using System.Threading;
using FlaUI.UIA3;
using WeAutoCommon.Models;
using WeChatAuto.Extentions;
using WeChatAuto.Exceptions;
using FlaUI.Core.Input;
using System.Drawing;
using WeChatAuto.Models;
using System.IO;
using WeAutoCommon.Extentions;
using Dm.util;
using System.Reflection;

namespace WeChatAuto.Components
{
    /// <summary>
    /// 微信客户端工厂,封装的微信客户端工厂，支持多微信实例
    /// </summary>
    public class WeChatClientFactory : IDisposable
    {
        // TODO: 每次微信版本变化应该检查这里是否需要修改.
        private const string CURRENT_WEIXIN_CLASSNAME = "Qt51514QWindowIcon";
        private bool _IsInit = false;
        private readonly AutoLogger<WeChatClientFactory> _logger;
        private IServiceProvider _serviceProvider;
        private readonly Dictionary<string, WeChatClient> _wxClientList = new Dictionary<string, WeChatClient>();
        private bool _disposed = false;
        private WeChatRecordVideo _recordVideo;
        private SemaphoreSlim monitorEvent = new SemaphoreSlim(1, 1);    //所有自动监听都应该受这个约束

        public string WechatVersion = "";  //微信版本号.

        public readonly static string MainActionThreadName = "wechatauto.sdk";
        public static UIThreadInvoker MainActionThreadInvoker;   //就是多微信的情况下，也是启用一个线程,因为这样虽然慢，但能实现更强的功能.

        /// <summary>
        /// 微信自动化客户端工厂
        /// </summary>
        /// <remarks>
        /// 注意：不应该自行调用，而是通过依赖注入获取实例。
        ///
        /// 示例：
        /// <![CDATA[
        /// var clientFactory = serviceProvider.GetRequiredService<WeChatClientFactory>();
        /// ]]>
        /// </remarks>
        public WeChatClientFactory(IServiceProvider serviceProvider)
        {
            MainActionThreadInvoker = new UIThreadInvoker(WeChatClientFactory.MainActionThreadName);
            _serviceProvider = serviceProvider;
            _logger = _serviceProvider.GetRequiredService<AutoLogger<WeChatClientFactory>>();
            _recordVideo = _serviceProvider.GetRequiredService<WeChatRecordVideo>();
            if (WeAutomation.Config.EnableRecordVideo)
            {
                var videoPath = _recordVideo.GlobalRecordVideo().GetAwaiter().GetResult();
                _logger.Trace($"开始录制视频,保存路径: {videoPath}");
            }
            _logger.Trace("微信客户端工厂初始化完成");
            InitOCRService();
        }

        /// <summary>
        /// 初始化OCR引擎
        /// </summary>
        private void InitOCRService()
        {
            OCRService oCRService = _serviceProvider.GetRequiredService<OCRService>();
            oCRService.InitOCREngin(WeAutomation.Config);
        }

        /// <summary>
        /// 微信客户端列表
        /// </summary>
        public Dictionary<string, WeChatClient> WeChatClientList
        {
            get
            {
                Init();
                return _wxClientList;
            }
        }
        /// <summary>
        /// 获取客户端名称列表
        /// </summary>
        /// <returns></returns>
        public List<string> GetWeChatClientNames()
        {
            Init();
            return _wxClientList.Keys.ToList();
        }

        /// <summary>
        /// 初始化微信窗口
        /// </summary>
        private void Init()
        {
            if (!_IsInit)
            {
                _FetchAllWxClients();
                _IsInit = true;
            }
        }

        /// <summary>
        /// 获取微信客户端
        /// </summary>
        /// <param name="name">微信客户端名称</param>
        /// <returns>微信客户端<see cref="WeChatClient"/></returns>
        /// <exception cref="Exception"></exception>
        public WeChatClient GetWeChatClient(string name)
        {
            Init();
            if (_wxClientList.ContainsKey(name))
            {
                return _wxClientList[name];
            }
            _logger.Error($"微信客户端[{name}]不存在，请检查微信是否打开");
            throw new WechatClientNotExistException($"微信客户端[{name}]不存在，请检查微信是否打开");
        }

        /// <summary>
        /// 获取微信客户端列表
        /// 微信客户端请参见<see cref="WeChatClient"/>
        /// </summary>
        /// <returns>微信客户端列表</returns>
        public Dictionary<string, WeChatClient> GetWeChatClientList()
        {
            Init();
            return _wxClientList;
        }

        /// <summary>
        /// 获取微信客户端
        /// </summary>
        /// <exception cref="Exception"></exception>
        private void _FetchAllWxClients()
        {
            if (_disposed)
            {
                return;
            }
            _wxClientList.Clear();
            _logger.Trace($"开始重新获取微信窗口（数据路线：{(WeChatClient.IsDatabaseRouteEnabled ? "Database Read" : "UI Automation")}）");
            try
            {
                MainActionThreadInvoker.Run(automation =>
                {
                    if (WeAutomation.Config.IsOptimizeMainWindowLayout)
                    {
                        //优化主窗口显示位置(新方法)
                        _GetAllWechatProcessId(automation)
                        .Bind(processIds => _InitWechatFramework(automation, processIds));
                    }
                    else
                    {
                        //不优化主窗口显示位置(旧方法，已舍序)
                        _GetTaskBarRoot(automation)
                        .Bind(taskBar => _GetNotifyIcons(taskBar))
                        .Bind(buttons => _ProcessNotifyButtons(automation, buttons));
                    }
                }).ConfigureAwait(false).GetAwaiter().GetResult();
            }
            catch (WechatNotOpenedException)
            {
                _logger.Error($"错误：没有打开的微信客户端");
                throw;
            }
            catch (WechatClientNotExistException)
            {
                _logger.Error($"错误：微信客户端不存在");
                throw;
            }
            catch (WechatNotSupportUITreeException)
            {
                _logger.Error($"错误：你的微信客户端不支持UI Tree");
                throw;
            }
            catch (Exception ex)
            {
                _logger.Error($"获取微信窗口失败: {ex.Message}");
                throw new Exception($"获取微信窗口失败: {ex.Message}");
            }
        }


        /// <summary>
        /// 获取任务栏根元素
        /// </summary>
        /// <param name="automation"></param>
        /// <returns></returns>
        private Maybe<AutomationElement> _GetTaskBarRoot(UIA3Automation automation)
        {
            var result = Retry.WhileNull(() => automation.GetDesktop().FindFirstChild(cf =>
                          cf.ByName(WeChatConstant.WECHAT_SYSTEM_TASKBAR).And(cf.ByClassName("Shell_TrayWnd"))),
                          timeout: TimeSpan.FromSeconds(5),
                          interval: TimeSpan.FromMilliseconds(200)).Result;
            if (result == null)
            {
                _logger.Error($"{nameof(WeChatClientFactory)} - {nameof(_GetTaskBarRoot)}:本系统的UI Tree可能不被支持，因为找不到任务栏");
            }
            return result.ToMaybe();
        }

        private Maybe<AutomationElement[]> _GetNotifyIcons(AutomationElement taskBar) => ShellNotifyHelper.GetNotifyIcons(taskBar);

        private Maybe<bool> _ProcessNotifyButtons(UIA3Automation automation, AutomationElement[] buttons)
        {
            try
            {
                var index = 0;
                foreach (var wxNotifyButton in buttons)
                {
                    index++;
                    _InitWechatAutomationFramework(automation, wxNotifyButton, index);
                }
                this._IsInit = true;
                _logger.Trace($"当前微信客户端数量: 共{_wxClientList.Count}个");
                return _IsInit.ToMaybe();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"获取UI Tree时出错，错误原因:{ex.ToString()}");
                throw;
            }
        }

        /// <summary>
        /// 初始化微信自动化整个框架
        /// </summary>
        /// <param name="automation"></param>
        /// <param name="wxNotifyButton"></param>
        /// <param name="index">任务栏索引</param>
        private void _InitWechatAutomationFramework(UIA3Automation automation, AutomationElement wxNotifyButton, int index)
        {
            DrawHightlightHelper.DrawHighlightExt(wxNotifyButton);
            RandomWait.Wait(100, 600);
            wxNotifyButton.AsButton().Click();
            RandomWait.Wait(100, 800);
            var topWindowProcessId = _GetTopWindowProcessIdResult();  //当前微信的processid
            //WindowsInputHelper.ForceEnglishInput((uint)topWindowProcessId.Result);
            RandomWait.Wait(100, 800);
            (OwerInfo info, Window window) result = __GetCurrentWxNickName(topWindowProcessId.Result, automation);
            result.window.Focus();
            var client = new WeChatClient(topWindowProcessId.Result, _serviceProvider, this, result.window, MainActionThreadInvoker, result.info, index, monitorEvent);
            _wxClientList.Add(result.info.NickName, client);
            // 后台增量同步已在独立线程运行；此处只等首轮结束，再初始化下一个号。
            // 纯 UI Automation 路线（UseDatabaseRead=false）没有数据库同步引擎，跳过等待。
            //_WaitInitialDatabaseSync(client);  //vip的database read功能
        }


        /// <summary>
        /// 获取顶部窗口进程ID
        /// </summary>
        /// <returns></returns>
        private RetryResult<int> _GetTopWindowProcessIdResult()
        => Retry.WhileException(() => WinApi.GetTopWindowProcessIdByClassName(CURRENT_WEIXIN_CLASSNAME),
            timeout: TimeSpan.FromSeconds(5),
            interval: TimeSpan.FromMilliseconds(200));


        private Maybe<List<int>> _GetAllWechatProcessId(UIA3Automation automation)
        {
            var result = _GetSystemWeChatProcessIdList();
            if (result.Count() == 0)
            {
                _logger.Error("错误：检查到系统中未打开微信窗口，请先打开微信，并且保持微信窗口处于显示状态！");
                throw new WechatNotOpenedException("错误：检查到系统中未打开微信窗口，请先打开微信，并且保持微信窗口处于显示状态！");
            }

            result = result.OrderBy(u => u).ToList();

            return result.ToMaybe();
        }

        private List<int> _GetSystemWeChatProcessIdList()
        {
            var snap = WeChatAction.Refresh("Weixin");
            var processes = WeChatAction.FindMains(snap);
            var result = new List<int>();
            foreach (var process in processes)
            {
                result.add(process.Id);
                WeChatAction.BringUp(process.Id);
                RandomWait.Wait(100, 300);
            }
            return result;
        }


        private Maybe<bool> _InitWechatFramework(UIA3Automation automation, List<int> processList)
        {
            try
            {
                var index = 0;
                var wechatList = new List<string>();
                Window beforeWin = null;

                __GetWechatVersion__(processList);
                // 社区版没有「强开 UI Tree」实现（仅 VIP 版提供）：这里只做只读探测，微信未开放 UI Tree 时给出提示。
                __EnsureUITreeAvailable__(processList, automation);
                foreach (var process in processList)
                {
                    index++;
                    _InitWechatAutomationFrameworkWithProcessId(automation, process, index, ref beforeWin);
                }
                this._IsInit = true;
                _logger.Trace("************************************************************");
                _logger.Trace("*                POWER BY WECHATAUTO.SDK                   *");
                _logger.Trace($"* 微信客户端: 共 {_wxClientList.Count} 个");
                _logger.Trace($"* 客户端列表: [{string.Join(", ", _wxClientList.Keys)}]");
                if (!string.IsNullOrWhiteSpace(this.WechatVersion))
                {
                    _logger.Trace($"* 当前微信版本号: {this.WechatVersion}");
                }
                _logger.Trace("************************************************************");
                return _IsInit.ToMaybe();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"获取UI Tree时出错，错误原因:{ex.ToString()}");
                throw;
            }
        }

        private void __GetWechatVersion__(List<int> processList)
        {
            if (processList.Count() == 0)
                return;
            var processId = processList.First();
            try
            {
                var version = WeChatVersionHelper.GetRunnintVersion(processId);
                if (!string.IsNullOrWhiteSpace(version))
                {
                    this.WechatVersion = version;
                }
            }
            catch (Exception ex)
            {
                _logger.Error($"获取微信版本号出错:{ex.ToString()}");
            }
        }

        /// <summary>
        /// 社区版不提供「强开 UI Tree」能力（仅 VIP 版提供）。
        /// <para>当 <c>WeAutomation.Config.IsForceOpenUITree</c> 为 <c>true</c> 时，只对每个微信进程做一次只读探测：
        /// 已开放 UI Tree 则什么都不做；未开放则抛出 <see cref="WechatNotSupportUITreeException"/>，
        /// 提示用户按本仓库 Issue 开放 UI Tree，或加入 VIP。</para>
        /// <para>窗口尚未出现等临时探测失败只记录警告，仍交给后续初始化重试。</para>
        /// </summary>
        private void __EnsureUITreeAvailable__(List<int> processList, UIA3Automation automation)
        {
            if (!WeAutomation.Config.IsForceOpenUITree)
                return;

            foreach (var pid in processList)
            {
                try
                {
                    if (__CheckUITreeExist(pid, automation))
                        continue;

                    // 社区版没有强开 UI Tree 的实现（仅 VIP 版提供），直接给出可操作的提示，不再写入微信内存。
                    const string message = "你的微信没有开放UI Tree,请查看本仓库的Issures开放你微信的UI Tree,或者加入VIP";
                    _logger.Error(message);
                    throw new WechatNotSupportUITreeException(message);
                }
                catch (WechatNotSupportUITreeException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    _logger.Warn($"PID {pid} 检查 UI Tree 失败: {ex.Message}");
                }
            }
        }

        private bool __CheckUITreeExist(int pid, UIA3Automation automation)
        {
            var desktop = automation.GetDesktop();
            var winRetry = Retry.WhileNull(() => desktop.FindFirstChild(cf => cf.ByClassName("mmui::MainWindow").Or(cf.ByClassName(CURRENT_WEIXIN_CLASSNAME)).And(cf.ByControlType(ControlType.Window)).And(cf.ByProcessId(pid))), TimeSpan.FromSeconds(1), TimeSpan.FromMilliseconds(200));
            if (winRetry.Success)
            {
                var win = winRetry.Result;
                var path = UITreeGlobal.Navigate_wechat;
                var buttonRetry = Retry.WhileNull(() => win.FindFirstByXPath(path), TimeSpan.FromSeconds(1), TimeSpan.FromMilliseconds(200));
                return buttonRetry.Success;
            }
            throw new WechatClientNotExistException($"错误:processid={pid}的微信不存在!");
        }

        private void _InitWechatAutomationFrameworkWithProcessId(UIA3Automation automation, int processId, int index, ref Window beforeWin)
        {
            //首先置顶微信
            WinApi.ActivateProcess(processId);
            // //关闭输入法,以方便Keyboard.Type函数正确
            // WindowsInputHelper.ForceEnglishInput((uint)processId);
            RandomWait.Wait(100, 400);
            (OwerInfo info, Window window) result = __GetCurrentWxNickName(processId, automation);
            result.window.Focus();
            var client = new WeChatClient(processId, _serviceProvider, this, result.window, MainActionThreadInvoker, result.info, index, monitorEvent);
            _wxClientList.Add(result.info.NickName, client);
            // 后台增量同步已在独立线程运行；此处只等首轮结束，再排窗口、再初始化下一个号。
            // 纯 UI Automation 路线（UseDatabaseRead=false）没有数据库同步引擎，跳过等待。
            //_WaitInitialDatabaseSync(client);  //vip的database read功能
            __MoveAndResize__(automation, processId, result.window, client, ref beforeWin, index);
        }

        /// <summary>
        /// 按当前数据路线决定是否等待本账号首轮数据库同步。
        /// <para>UseDatabaseRead=true：等待 hot-sync 首轮结束（多账号时串行初始化，避免抢 IO）；</para>
        /// <para>UseDatabaseRead=false：纯 UI Automation，直接返回，不做任何数据库相关等待。</para>
        /// </summary>
        // private void _WaitInitialDatabaseSync(WeChatClient client)
        // {
        //     if (!WeChatClient.IsDatabaseRouteEnabled)
        //         return;
        //     client.WaitInitialHotSync();
        // }
        /// <summary>
        /// 重新排列微信窗口
        /// </summary>
        private void __MoveAndResize__(UIA3Automation automation, int processId, Window currentWin, WeChatClient client, ref Window beforeWin, int index)
        {
            if (currentWin.Patterns.Window.Pattern.WindowVisualState == WindowVisualState.Maximized)
            {
                currentWin.Patterns.Window.Pattern.SetWindowVisualState(WindowVisualState.Normal);
            }
            //先改变尺寸.
            var ratio = DpiHelper.GetScaleForWindow(currentWin.Properties.NativeWindowHandle);
            var width = (int)(728 * ratio);
            var height = (int)(784 * ratio);
            Win32WindowHelper.ResizeWindow(currentWin.Properties.NativeWindowHandle, width, height);
            RandomWait.Wait(800, 1500);
            var topSetep = (int)(48 * ratio);
            if (index < 3)
            {
                var workArea = System.Windows.Forms.Screen.PrimaryScreen.WorkingArea;
                var point = Point.Empty;

                if (beforeWin == null)
                {
                    point.X = workArea.Width - currentWin.BoundingRectangle.Width - 30;
                    point.Y = (int)((workArea.Height - currentWin.BoundingRectangle.Height) / 2) - topSetep;
                }
                else
                {
                    point.X = beforeWin.BoundingRectangle.X - beforeWin.BoundingRectangle.Width - 20;
                    point.Y = beforeWin.BoundingRectangle.Y;
                }
                currentWin.Move(point.X, point.Y);
                RandomWait.Wait(100, 600);
            }
            beforeWin = currentWin;
        }


        //得到最新窗口的nickName等信息.
        private (OwerInfo info, Window window) __GetCurrentWxNickName(int processID, UIA3Automation automation)
        {
            try
            {
                var desktop = automation.GetDesktop();
                var windowRetry = Retry.WhileNull(() => desktop.FindFirstChild(cf => cf.ByControlType(ControlType.Window).And(cf.ByClassName("mmui::MainWindow")).And(cf.ByProcessId(processID))),
                                     timeout: TimeSpan.FromSeconds(5),
                                     interval: TimeSpan.FromMilliseconds(200));
                if (windowRetry.Success)
                {
                    var wxTempwindow = windowRetry.Result.AsWindow();
                    RandomWait.Wait(300, 600);
                    OwerInfo info = new OwerInfo();
                    wxTempwindow.Focus();
                    RandomWait.Wait(300, 600);
                    var toolBar = wxTempwindow.FindFirstDescendant(cf => cf.ByAutomationId("MainView.main_tabbar").And(cf.ByName("导航")).And(cf.ByControlType(ControlType.ToolBar)));
                    var button = toolBar.FindFirstChild(cf => cf.ByName("微信").And(cf.ByClassName("mmui::XTabBarItem")).And(cf.ByControlType(ControlType.Button)));
                    var point1 = button.GetClickablePoint();
                    var topInterval = (int)(WeAutomation.Config.AvatorToWeixinButtonOffsetY * DpiHelper.GetScaleForWindow(wxTempwindow.Properties.NativeWindowHandle));
                    var point2 = new Point(point1.X, point1.Y - topInterval);
                    Mouse.Position = point2;
                    Mouse.LeftClick();
                    RandomWait.Wait(300, 800);
                    var windowResult = Retry.WhileNull<AutomationElement>(() => desktop.FindFirstChild(cf => cf.ByName("Weixin").
                        And(cf.ByProcessId(wxTempwindow.Properties.ProcessId))),
                        timeout: TimeSpan.FromSeconds(2), interval: TimeSpan.FromMilliseconds(200));
                    if (windowResult.Success)
                    {
                        var window = windowResult.Result.AsWindow();
                        window.DrawHighlightExt();
                        button = window.FindFirstDescendant(cf => cf.ByAutomationId("head_image_v_view.head_view_").And(cf.ByControlType(ControlType.Button))
                            .And(cf.ByProcessId(wxTempwindow.Properties.ProcessId)));
                        button?.DrawHighlightExt();
                        if (button != null)
                        {
                            var wxid = button.GetParent().GetParent().FindFirstDescendant(cf => cf.ByName("微信号：").And(cf.ByControlType(ControlType.Text)));
                            if (wxid != null)
                            {
                                wxid.DrawHighlightExt();
                                wxid = wxid.GetSibling(1);
                                if (wxid != null)
                                {
                                    info.WxId = wxid.Name.Trim();
                                    info.NickName = button.Name.Trim();
                                    var avatorPath = Path.Combine(AppContext.BaseDirectory, "Avator");
                                    if (!Directory.Exists(avatorPath))
                                    {
                                        Directory.CreateDirectory(avatorPath);
                                    }
                                    avatorPath = Path.Combine(avatorPath, $"{info.WxId}.png");
                                    button.CaptureToFile(avatorPath);
                                    info.AvatorPath = avatorPath;
                                }
                            }
                            RandomWait.Wait(50, 600);
                        }
                    }
                    return (info, wxTempwindow);
                }

                throw new Exception("没有获取到窗口");
            }
            catch (Exception ex)
            {
                _logger.Error(ex.ToString());
                throw new WechatNotSupportUITreeException($"错误: 腾迅没有公开 processID={processID} 的微信的UI Tree,请参照链接解决：https://github.com/scottfly189/WeChatAuto.SDK/issues/3");
            }
        }


        /// <summary>
        /// 释放资源
        /// </summary>
        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }
        ~WeChatClientFactory()
        {
            Dispose(false);
        }
        protected virtual void Dispose(bool disposing)
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;
            if (disposing)
            {
                if (WeAutomation.Config.EnableMouseKeyboardSimulator)
                {
                    KMSimulatorService.CloseDevice();
                }

                if (WeAutomation.Config.EnableRecordVideo)
                {
                    _recordVideo?._VideoRecorder?.Stop();
                    _recordVideo?._VideoRecorder?.Dispose();
                }
                if (_wxClientList != null && _wxClientList.Count > 0)
                {
                    foreach (var client in _wxClientList)
                    {
                        client.Value?.Dispose();
                    }
                }
                MainActionThreadInvoker.Dispose();   //将微信自动化的线程释放.
            }
        }
    }
}