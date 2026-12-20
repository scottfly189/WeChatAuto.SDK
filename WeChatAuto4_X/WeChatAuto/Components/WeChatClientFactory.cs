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
            // 头像浮窗已在 __GetCurrentWxNickName 内部（键鼠守卫仍生效时）关闭并聚焦主窗口。
            (OwerInfo info, Window window) result = __GetCurrentWxNickName(topWindowProcessId.Result, automation);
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

            // 第二遍：所有账号都唤出后，再统一把每个主窗口抬到 z-order 顶部。
            // 第一遍 BringUp 依赖抢前台，第二个账号可能因前台权限/时序没被抬上来；
            // 这里用不激活的 SetWindowPos 只调整 z-order，确保多账号窗口全部排在其它程序之前。
            foreach (var pid in result)
            {
                if (!WeChatAction.RaiseMainWindowToTop(pid))
                {
                    WeChatAction.BringUp(pid);
                    RandomWait.Wait(100, 200);
                    if (!WeChatAction.RaiseMainWindowToTop(pid))
                    {
                        _logger.Warn($"把微信主窗口抬到最上层失败：pid={pid}（窗口可能未显示或已最小化）");
                    }
                }
                RandomWait.Wait(50, 100);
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
            // 头像浮窗已在 __GetCurrentWxNickName 内部（键鼠守卫仍生效时）关闭并聚焦主窗口。
            (OwerInfo info, Window window) result = __GetCurrentWxNickName(processId, automation);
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


        /// <summary>
        /// 按进程号找微信主窗口的 HWND（布局阶段还不能依赖 UIA 树）。
        /// 优先复用 <see cref="WeChatAction.FindMainHwnd"/>（Qt 版微信：类名含 QWindowIcon、标题「微信」），
        /// 其次按新版微信的 <c>mmui::MainWindow</c> 类名找，最后退回系统主窗口句柄；找不到返回 <see cref="IntPtr.Zero"/>。
        /// </summary>
        private static IntPtr __FindWechatMainWindowHandle(int processId)
        {
            var hwnd = WeChatAction.FindMainHwnd(processId);
            if (hwnd != IntPtr.Zero)
                return hwnd;

            var windows = WeChatAction.ListWindows(processId);
            if (windows == null || windows.Count == 0)
                return IntPtr.Zero;

            var main = windows.FirstOrDefault(w =>
                w.Class != null && w.Class.IndexOf("mmui::MainWindow", StringComparison.OrdinalIgnoreCase) >= 0);
            if (main.Hwnd != IntPtr.Zero)
                return main.Hwnd;

            var titled = windows.FirstOrDefault(w =>
                w.Visible && (w.Title == "微信" || w.Title == "Weixin")
                && (w.Class == null || w.Class.IndexOf("WxTrayIcon", StringComparison.OrdinalIgnoreCase) < 0));
            if (titled.Hwnd != IntPtr.Zero)
                return titled.Hwnd;

            try
            {
                using var process = System.Diagnostics.Process.GetProcessById(processId);
                return process.MainWindowHandle;
            }
            catch
            {
                return IntPtr.Zero;
            }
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
                if (!windowRetry.Success)
                {
                    // 主窗口 mmui::MainWindow 在 UIA 中找不到：仍按原来的 UI Tree 不可用处理。
                    _logger.Error($"pid={processID} 未找到微信主窗口 mmui::MainWindow，按 UI Tree 不可用处理。");
                    throw new WechatNotSupportUITreeException($"错误: 腾迅没有公开 processID={processID} 的微信的UI Tree,请参照链接解决：https://github.com/scottfly189/WeChatAuto.SDK/issues/3");
                }

                var wxTempwindow = windowRetry.Result.AsWindow();
                // 【键鼠守卫范围】点头像 → 等头像浮窗出现 → UIA 读取 wxid/昵称/头像 → 关闭头像浮窗。
                // 守卫线程持有 BlockInput 直到 finally 关闭浮窗之后才释放：这一整段 UIA 操作都不受操作人键鼠影响，
                // 不会点偏，也不会让头像浮窗被操作人点掉；自动化的鼠标点击通过 RunInput 投递到守卫线程执行。
                // UIA 查找/读取仍留在当前 UI 线程（SDK 单 UIA 线程约束）。全程最长 20 秒，超时由守卫线程强制解除。
                using var inputGuard = HumanInputGuard.Begin(TimeSpan.FromSeconds(20));
                if (!inputGuard.IsBlocked)
                {
                    _logger.Warn($"pid={processID} 键鼠输入屏蔽未生效（BlockInput 返回失败）。请确认 SDK 以管理员身份运行且处于交互式桌面；继续执行。");
                }
                try
                {
                    RandomWait.Wait(300, 600);
                    //点头像前强前置，目标用已找到的 mmui::MainWindow 句柄，不只依赖 Process.MainWindowHandle。
                    var mainHwnd = __FindForegroundTargetHandle(processID, wxTempwindow.Properties.NativeWindowHandle);
                    __EnsureForeground(processID, mainHwnd, "读取昵称前置", ForegroundRetryCount);
                    RandomWait.Wait(300, 600);
                    var toolBar = wxTempwindow.FindFirstDescendant(cf => cf.ByAutomationId("MainView.main_tabbar").And(cf.ByName("导航").Or(cf.ByName("導航")).Or(cf.ByName("Navigation"))).And(cf.ByControlType(ControlType.ToolBar)));
                    if (toolBar == null)
                    {
                        _logger.Error($"pid={processID} 微信主窗口已找到，但 UI Tree 中没有导航栏（MainView.main_tabbar），按 UI Tree 不可用处理。");
                        throw new WechatNotSupportUITreeException($"错误: 腾迅没有公开 processID={processID} 的微信的UI Tree,请参照链接解决：https://github.com/scottfly189/WeChatAuto.SDK/issues/3");
                    }
                    var button = toolBar.FindFirstChild(cf => (cf.ByName("微信").Or(cf.ByName("WeChat").Or(cf.ByName("Weixin")))).And(cf.ByClassName("mmui::XTabBarItem")).And(cf.ByControlType(ControlType.Button)));
                    if (button == null)
                    {
                        _logger.Error($"pid={processID} 导航栏已找到，但其中没有「微信」按钮，按 UI Tree 不可用或界面结构变化处理。");
                        throw new WechatNotSupportUITreeException($"错误: 腾迅没有公开 processID={processID} 的微信的UI Tree,请参照链接解决：https://github.com/scottfly189/WeChatAuto.SDK/issues/3");
                    }
                    var point1 = button.GetClickablePoint();
                    var topInterval = (int)(WeAutomation.Config.AvatorToWeixinButtonOffsetY * DpiHelper.GetScaleForWindow(wxTempwindow.Properties.NativeWindowHandle));
                    var point2 = new Point(point1.X, point1.Y - topInterval);
                    // P2: 点击前核对前台是否为目标主窗（或其子窗/弹出窗），不是就强前置并有限重试；仍不是就不点。
                    // 弹窗读取失败时最多重试一次：重试前先关闭可能残留的头像浮窗并重新前置主窗口。
                    const int AvatarClickAttempts = 2;
                    for (int clickAttempt = 1; clickAttempt <= AvatarClickAttempts; clickAttempt++)
                    {
                        if (!__EnsureForeground(processID, mainHwnd, $"点头像前校验（第 {clickAttempt}/{AvatarClickAttempts} 次）", ForegroundRetryCount))
                        {
                            var msg = $"pid={processID} 微信主窗口未能前置到前台，已取消点击头像，避免点到其它窗口。{__DescribeForeground(processID, mainHwnd)}";
                            _logger.Error(msg);
                            throw new WxForegroundOrNickNameException(msg);
                        }
                        try
                        {
                            // BlockInput 只放行“调用 BlockInput 的那条线程”自己发出的输入。
                            // 守卫类的专用线程持有屏蔽并把这次 FlaUI 鼠标点击投递给守卫线程执行；
                            // 在守卫线程上贴着点击再校验一次前台与命中窗口，避免 UI 线程校验后被其它程序抢焦点/遮挡而点到别的窗口。
                            // UIA 查找/读取仍在当前 UI 线程。本方法刻意不走硬件键鼠模拟器 skm：
                            // skm 的 HID 输入在系统看来是物理输入，会被 BlockInput 一并屏蔽。
                            inputGuard.RunInput(() =>
                            {
                                if (!WeChatAction.IsForegroundOf(mainHwnd))
                                {
                                    WeChatAction.ForceForegroundHwnd(mainHwnd);
                                }
                                if (!WeChatAction.IsForegroundOf(mainHwnd))
                                {
                                    throw new WxForegroundOrNickNameException($"pid={processID} 头像点击前微信主窗口不在前台，已取消点击。{__DescribeForeground(processID, mainHwnd)}");
                                }
                                if (!WeChatAction.IsPointOnProcessWindow(point2.X, point2.Y, processID))
                                {
                                    throw new WxForegroundOrNickNameException($"pid={processID} 头像点击坐标 ({point2.X},{point2.Y}) 未落在微信窗口上（可能被其它程序遮挡），已取消点击。{__DescribeForeground(processID, mainHwnd)}");
                                }
                                Mouse.Position = point2;
                                Mouse.LeftClick();
                            });
                        }
                        catch (WxForegroundOrNickNameException ex)
                        {
                            if (clickAttempt >= AvatarClickAttempts)
                            {
                                throw;
                            }
                            _logger.Warn($"pid={processID} 第 {clickAttempt}/{AvatarClickAttempts} 次头像点击前校验失败，准备重试：{ex.Message}");
                            RandomWait.Wait(100, 300);
                            continue;
                        }
                        RandomWait.Wait(300, 800);
                        var windowResult = Retry.WhileNull<AutomationElement>(() => desktop.FindFirstChild(cf => cf.ByName("Weixin").
                            And(cf.ByProcessId(wxTempwindow.Properties.ProcessId))),
                            timeout: TimeSpan.FromSeconds(2), interval: TimeSpan.FromMilliseconds(200));
                        if (windowResult.Success)
                        {
                            var window = windowResult.Result.AsWindow();
                            window.DrawHighlightExt();
                            var headButton = window.FindFirstDescendant(cf => cf.ByAutomationId("head_image_v_view.head_view_").And(cf.ByControlType(ControlType.Button))
                                .And(cf.ByProcessId(wxTempwindow.Properties.ProcessId)));
                            headButton?.DrawHighlightExt();
                            if (headButton != null)
                            {
                                var wxid = headButton.GetParent().GetParent().FindFirstDescendant(cf => (cf.ByName("微信号：").Or(cf.ByName("WeChat ID: ")).Or(cf.ByName("Weixin ID:")).Or(cf.ByName("微信 ID:"))).And(cf.ByControlType(ControlType.Text)));
                                if (wxid != null)
                                {
                                    wxid.DrawHighlightExt();
                                    wxid = wxid.GetSibling(1);
                                    if (wxid != null)
                                    {
                                        OwerInfo info = new OwerInfo();
                                        info.WxId = wxid.Name.Trim();
                                        info.NickName = headButton.Name.Trim();
                                        var avatorPath = Path.Combine(AppContext.BaseDirectory, "Avator");
                                        if (!Directory.Exists(avatorPath))
                                        {
                                            Directory.CreateDirectory(avatorPath);
                                        }
                                        avatorPath = Path.Combine(avatorPath, $"{info.WxId}.png");
                                        headButton.CaptureToFile(avatorPath);
                                        info.AvatorPath = avatorPath;
                                        RandomWait.Wait(50, 600);
                                        return (info, wxTempwindow);
                                    }
                                }
                            }
                        }
                        if (clickAttempt < AvatarClickAttempts)
                        {
                            // 浮窗可能已出现但没读到内容，先关掉它再重试。
                            __CloseAvatarPopup(wxTempwindow);
                            RandomWait.Wait(100, 300);
                            _logger.Warn($"pid={processID} 第 {clickAttempt}/{AvatarClickAttempts} 次点击头像后未读取到昵称/微信号，准备重试。{__DescribeForeground(processID, mainHwnd)}");
                        }
                    }
                    var failMsg = $"pid={processID} 已点击头像，但未能读取昵称/微信号：头像弹窗没有出现，或弹窗里没有头像按钮。{__DescribeForeground(processID, __FindForegroundTargetHandle(processID, IntPtr.Zero))}";
                    _logger.Error(failMsg);
                    throw new WxForegroundOrNickNameException(failMsg);
                }
                finally
                {
                    // 无论读取成功还是失败，都在守卫仍生效时把主窗口拉回焦点，关闭头像浮窗，避免它留在屏幕上干扰后续初始化。
                    __CloseAvatarPopup(wxTempwindow);
                }
            }
            catch (WxForegroundOrNickNameException)
            {
                // 窗口未前置 / 点头像失败 / 读不到昵称：保留真实原因，不再包装成 UI Tree 异常。
                throw;
            }
            catch (WechatNotSupportUITreeException)
            {
                throw;
            }
            catch (TimeoutException ex)
            {
                var msg = $"pid={processID} 读取昵称/微信号时键鼠屏蔽守卫已超时（20 秒）并自动解除，已取消头像点击：{ex.Message}";
                _logger.Error(msg);
                throw new WxForegroundOrNickNameException(msg);
            }
            catch (Exception ex)
            {
                _logger.Error(ex.ToString());
                throw new WechatNotSupportUITreeException($"错误: 腾迅没有公开 processID={processID} 的微信的UI Tree,请参照链接解决：https://github.com/scottfly189/WeChatAuto.SDK/issues/3");
            }
        }

        private const int ForegroundRetryCount = 3;

        /// <summary>
        /// 窗口未能前置、点头像失败或读不到昵称。只在工厂内部用于区分真实原因；_FetchAllWxClients 会把它包装成普通 <see cref="Exception"/>，消息保留真实原因。
        /// </summary>
        private sealed class WxForegroundOrNickNameException : Exception
        {
            public WxForegroundOrNickNameException(string message) : base(message)
            {
            }
        }

        /// <summary>
        /// 选前置目标句柄：优先已找到的 mmui::MainWindow 句柄，其次该进程可见的 mmui::MainWindow，
        /// 再退回 <see cref="__FindWechatMainWindowHandle"/>（不依赖标题「微信」也能按类名找到）。
        /// </summary>
        private static IntPtr __FindForegroundTargetHandle(int processId, IntPtr preferred)
        {
            if (preferred != IntPtr.Zero)
                return preferred;
            try
            {
                var windows = WeChatAction.ListWindows(processId);
                if (windows != null)
                {
                    var mmui = windows.FirstOrDefault(w =>
                        w.Visible && w.Class != null && w.Class.IndexOf("mmui::MainWindow", StringComparison.OrdinalIgnoreCase) >= 0);
                    if (mmui.Hwnd == IntPtr.Zero)
                    {
                        mmui = windows.FirstOrDefault(w =>
                            w.Class != null && w.Class.IndexOf("mmui::MainWindow", StringComparison.OrdinalIgnoreCase) >= 0);
                    }
                    if (mmui.Hwnd != IntPtr.Zero)
                        return mmui.Hwnd;
                }
            }
            catch
            {
            }
            return __FindWechatMainWindowHandle(processId);
        }

        private static string __DescribeForeground(int processId, IntPtr target)
        {
            var fg = WeChatAction.GetForegroundHwnd();
            var main = WeChatAction.GetProcessMainWindowHandle(processId);
            return $" [前置状态 pid={processId} target=0x{target.ToInt64():X} MainWindowHandle=0x{main.ToInt64():X} foreground=0x{fg.ToInt64():X} foregroundPid={WeChatAction.GetWindowPid(fg)} isForeground={WeChatAction.IsForegroundOf(target)} visible={WeChatAction.IsHwndVisible(target)} minimized={WeChatAction.IsHwndMinimized(target)}]";
        }

        /// <summary>
        /// 强前置并校验前台。已在前台则不再抢；否则最多尝试 maxAttempts 次。每次尝试都记录诊断日志。
        /// </summary>
        private bool __EnsureForeground(int processId, IntPtr target, string scene, int maxAttempts)
        {
            if (target == IntPtr.Zero)
            {
                _logger.Warn($"{scene} 前置诊断 pid={processId} 未找到目标窗口句柄，无法前置。");
                return false;
            }
            if (WeChatAction.IsForegroundOf(target))
            {
                _logger.Trace($"{scene} 前置诊断 pid={processId} target=0x{target.ToInt64():X} 已在前台，无需前置。{__DescribeForeground(processId, target)} attempt=0/{maxAttempts}");
                return true;
            }
            for (int attempt = 1; attempt <= maxAttempts; attempt++)
            {
                WeChatAction.ForceForegroundHwnd(target);
                RandomWait.Wait(100, 200);
                bool ok = WeChatAction.IsForegroundOf(target);
                var fg = WeChatAction.GetForegroundHwnd();
                var line = $"{scene} 前置诊断 pid={processId} target=0x{target.ToInt64():X} MainWindowHandle=0x{WeChatAction.GetProcessMainWindowHandle(processId).ToInt64():X} foreground=0x{fg.ToInt64():X} foregroundPid={WeChatAction.GetWindowPid(fg)} success={ok} visible={WeChatAction.IsHwndVisible(target)} minimized={WeChatAction.IsHwndMinimized(target)} attempt={attempt}/{maxAttempts}";
                if (ok)
                {
                    _logger.Trace(line);
                    return true;
                }
                _logger.Warn(line);
                RandomWait.Wait(150, 300);
            }
            return false;
        }

        /// <summary>
        /// 关闭头像浮窗：把主窗口重新拉回焦点/前台（与旧实现在本方法返回后调用方 Focus 主窗口一致）。
        /// 仅应在键鼠守卫仍生效时调用；关闭失败不影响已经读取到的账号信息。
        /// </summary>
        private void __CloseAvatarPopup(Window mainWindow)
        {
            try
            {
                mainWindow.Focus();
            }
            catch (Exception ex)
            {
                _logger.Warn($"关闭头像浮窗失败（继续初始化）：{ex.Message}");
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