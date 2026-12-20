using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace WeAutoCommon.Utils
{
    /// <summary>
    /// 临时屏蔽本机物理键盘/鼠标输入，用于保护很短的一段自动化操作（例如初始化时点击头像读取昵称）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 设计要点：Windows 的 <c>BlockInput</c> 规定“只有调用 BlockInput(TRUE) 的那条线程才能解除屏蔽”，
    /// 而且屏蔽期间只有该线程自己通过 SendInput 发出的输入仍能生效。为了同时满足下面两点：
    /// 1) 自动化自己的鼠标点击可以照常执行；
    /// 2) 即使调用方线程卡死，也要在超时后强制解除屏蔽；
    /// 本类不能直接在当前线程上 Begin/End，而是由一条专用的“守卫线程”持有 BlockInput：
    /// - 守卫线程调用 BlockInput(TRUE)；
    /// - 需要发送的自动化输入通过 <see cref="RunInput"/> 投递到守卫线程执行（它发出的 SendInput 不受屏蔽）；
    /// - 守卫线程自带超时兜底，超时后由它自己调用 BlockInput(FALSE) 并退出，不依赖调用方线程恢复。
    /// 因此，调用方的 UIA/窗口消息/截图等非输入操作仍可在原线程正常执行；但调用方线程自己直接调用
    /// SendInput、keybd_event、FlaUI Mouse/Keyboard 等输入会被屏蔽，必须改走 <see cref="RunInput"/>。
    /// </para>
    /// <para>
    /// 约束与注意事项：
    /// 1. 仅作用于调用线程所在的交互式会话/桌面；在 Windows 服务（Session 0）中调用不会屏蔽用户桌面的输入。
    /// 2. 在 UAC 开启的环境下通常需要以管理员（高完整性）身份运行才真正生效；BlockInput 失败时
    ///    <see cref="IsBlocked"/> 为 false，本类不会抛异常，调用方应记录日志并决定是否继续。
    /// 3. 无法屏蔽 Ctrl+Alt+Del、UAC 安全桌面、锁屏界面等安全桌面；按 Ctrl+Alt+Del 时系统会自行解除屏蔽。
    /// 4. 屏蔽范围是整台机器当前桌面的物理键鼠（不只是本进程窗口），会直接影响正在使用电脑的人；
    ///    请只包住最短的必要区间，不要用来包裹长时间任务。Begin 前若用户正按住键盘或鼠标键，
    ///    屏蔽期间松开会丢失，可能产生“卡键”，建议在用户未按键时使用或尽量缩短屏蔽时间。
    /// 5. 硬件键鼠模拟器（如 skm.dll 控制的 USB HID 设备）在系统看来就是真实硬件，其输入会被 BlockInput
    ///    一并屏蔽。需要同时使用硬件模拟器的自动化路径不要使用本类；本类只支持由守卫线程通过 SendInput
    ///    发送的软件输入。
    /// 6. 同一时间只允许一个实例生效（不支持嵌套或并发）；再次 Begin 会抛 <see cref="InvalidOperationException"/>。
    /// 7. <see cref="RunInput"/> 的委托在守卫线程上执行，必须快速且只做输入相关的 Win32 调用；
    ///    不要在委托里访问 UIA 元素、等待、阻塞 IO 或做耗时操作，否则会推迟超时兜底和 <see cref="End"/> 的返回。
    ///    委托抛出的异常会在调用方原样抛出。
    /// 8. <see cref="Begin"/> 在尝试调用 BlockInput 后开始计时，默认最多保持 15 秒；无论 BlockInput 是否成功，
    ///    守卫线程最长存活时间都受该上限约束，达到上限后会主动解除屏蔽（若已屏蔽）并退出，
    ///    此后 <see cref="RunInput"/> 抛 <see cref="TimeoutException"/>。正常路径仍应使用 using / Dispose / End
    ///    及时结束，不要依赖超时兜底。超时只保证解除屏蔽，不保证被保护的操作成功。
    /// 9. 本类不处理鼠标位置、焦点、窗口遮挡、按键状态恢复等业务问题，只负责输入的屏蔽/放行。
    /// </para>
    /// <example>
    /// <code>
    /// using var guard = HumanInputGuard.Begin(TimeSpan.FromSeconds(15));
    /// if (!guard.IsBlocked) { /* 记录日志：屏蔽未生效，按需决定是否继续 */ }
    ///
    /// // UIA / 窗口消息等非输入操作在当前 UI 线程执行
    /// var point = element.GetClickablePoint();
    ///
    /// // 自动化输入由守卫线程发送，才能穿过 BlockInput
    /// guard.RunInput(() =&gt;
    /// {
    ///     Mouse.Position = point;
    ///     Mouse.LeftClick();
    /// });
    /// </code>
    /// </example>
    /// </remarks>
    public sealed class HumanInputGuard : IDisposable
    {
        /// <summary>
        /// 默认最长屏蔽时间：15 秒。超时后守卫线程会强制解除屏蔽。
        /// </summary>
        public static readonly TimeSpan DefaultMaxDuration = TimeSpan.FromSeconds(15);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool BlockInput([MarshalAs(UnmanagedType.Bool)] bool fBlockIt);

        /// <summary>
        /// 当前进程内生效的守卫数量。BlockInput 的解除与阻塞线程绑定，
        /// 第二个守卫的 BlockInput(TRUE) 也会失败，因此这里直接禁止并发/嵌套。
        /// </summary>
        private static int _activeGuards;

        private readonly BlockingCollection<InputRequest> _requests = new BlockingCollection<InputRequest>();
        private readonly Thread _guardThread;
        private readonly ManualResetEventSlim _ready = new ManualResetEventSlim(false);
        private readonly ManualResetEventSlim _exited = new ManualResetEventSlim(false);
        private readonly object _stateLock = new object();
        private readonly Stopwatch _lifetime = new Stopwatch();
        private readonly TimeSpan _maxDuration;

        private volatile bool _blocked;
        private volatile bool _ending;
        private volatile bool _expired;
        private int _disposed;

        /// <summary>
        /// 本次守卫是否成功调用了 BlockInput(TRUE)。为 false 通常表示权限不足、
        /// 输入已被其他线程屏蔽，或当前不在交互式桌面。
        /// </summary>
        public bool IsBlocked => _blocked;

        /// <summary>
        /// 是否已经达到最长屏蔽时间并由守卫线程自动解除。超时后不能再调用 <see cref="RunInput"/>。
        /// </summary>
        public bool IsExpired => _expired;

        private HumanInputGuard(TimeSpan maxDuration)
        {
            _maxDuration = maxDuration;
            _guardThread = new Thread(GuardThreadMain)
            {
                IsBackground = true,
                Name = "HumanInputGuard"
            };
        }

        /// <summary>
        /// 开始屏蔽本机物理键鼠输入。返回时屏蔽已经生效（或已确认失败，见 <see cref="IsBlocked"/>）。
        /// 调用方应在 using / try-finally 中结束守卫；最长屏蔽时间到达后守卫线程也会自行解除。
        /// </summary>
        /// <param name="maxDuration">
        /// 守卫最长存活/屏蔽时间，null 表示使用 <see cref="DefaultMaxDuration"/>（15 秒）。
        /// 该时间从 BlockInput 尝试调用后开始计算，即使 BlockInput 未成功也会按时退出。
        /// </param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxDuration"/> 不大于零。</exception>
        /// <exception cref="InvalidOperationException">当前已有另一个 HumanInputGuard 生效（不支持嵌套/并发）。</exception>
        public static HumanInputGuard Begin(TimeSpan? maxDuration = null)
        {
            TimeSpan duration = maxDuration ?? DefaultMaxDuration;
            if (duration <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(maxDuration), "键鼠屏蔽时长必须大于零。");
            }

            if (Interlocked.CompareExchange(ref _activeGuards, 1, 0) != 0)
            {
                throw new InvalidOperationException("同一时间只允许一个 HumanInputGuard 生效，不支持嵌套或并发调用。");
            }

            try
            {
                var guard = new HumanInputGuard(duration);
                guard._guardThread.Start();
                // 等待守卫线程完成 BlockInput 尝试，保证 Begin 返回时屏蔽状态已经确定。
                guard._ready.Wait();
                return guard;
            }
            catch
            {
                // 线程启动失败等异常路径下释放占位，避免之后永远无法 Begin。
                Interlocked.Exchange(ref _activeGuards, 0);
                throw;
            }
        }

        /// <summary>
        /// 在守卫线程上执行一段自动化输入（通常只包含鼠标/键盘的 Win32 输入调用）。
        /// 守卫线程是持有 BlockInput 的线程，因此它发出的输入可以在屏蔽期间生效。
        /// 本方法同步等待委托完成，并原样传播委托抛出的异常。
        /// </summary>
        /// <param name="input">
        /// 必须快速、只做输入操作的委托。不要在这里访问 UIA 元素、等待或执行耗时/阻塞操作；
        /// 该委托运行在守卫线程而不是调用方线程上。
        /// </param>
        /// <exception cref="ArgumentNullException"><paramref name="input"/> 为 null。</exception>
        /// <exception cref="ObjectDisposedException">守卫已结束。</exception>
        /// <exception cref="TimeoutException">守卫已达到最长屏蔽时间并自动解除，不再发送输入。</exception>
        public void RunInput(Action input)
        {
            if (input == null)
            {
                throw new ArgumentNullException(nameof(input));
            }

            if (Volatile.Read(ref _disposed) != 0)
            {
                throw new ObjectDisposedException(nameof(HumanInputGuard));
            }

            if (_expired)
            {
                throw new TimeoutException("键鼠屏蔽守卫已达到最长时长并自动解除，拒绝继续发送自动化输入。");
            }

            var request = new InputRequest(input);
            lock (_stateLock)
            {
                if (_ending)
                {
                    throw new ObjectDisposedException(nameof(HumanInputGuard));
                }

                _requests.Add(request);
            }

            // 同步等待守卫线程执行；其内部异常会通过 Task 的 GetResult 原样抛出。
            request.Completion.GetAwaiter().GetResult();
        }

        /// <summary>
        /// 结束屏蔽并等待守卫线程退出。可重复调用；超时兜底之后调用也安全。
        /// 不要在 <see cref="RunInput"/> 的委托内部调用本方法。
        /// </summary>
        public void End()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            lock (_stateLock)
            {
                _ending = true;
                if (!_requests.IsAddingCompleted)
                {
                    _requests.CompleteAdding();
                }
            }

            // 守卫线程负责解除 BlockInput；等它退出可确保 End 返回时不会留下仍在生效的屏蔽。
            // 输入委托必须足够快；若委托自身卡死，窗口消息/超时计时都无法在其执行期间生效。
            _exited.Wait();
        }

        /// <summary>
        /// 与 <see cref="End"/> 等价，便于 using 使用。
        /// </summary>
        public void Dispose()
        {
            End();
        }

        private void GuardThreadMain()
        {
            bool acquired = false;
            try
            {
                // 必须在守卫线程上调用和解除；保证 RunInput 中的 SendInput 由同一线程发出。
                acquired = BlockInput(true);
                _blocked = acquired;
                if (!acquired)
                {
                    Trace.WriteLine($"[HumanInputGuard] BlockInput(true) 失败，Win32Error={Marshal.GetLastWin32Error()}。" +
                                    "输入未被屏蔽：请确认进程以管理员身份运行、位于交互式桌面，且输入没有被其他线程屏蔽。");
                }

                _lifetime.Start();
                _ready.Set();

                while (true)
                {
                    if (_ending)
                    {
                        break;
                    }

                    // 先检查兜底时间：即使调用方线程随后卡死，守卫线程也会到达这里。
                    var remaining = _maxDuration - _lifetime.Elapsed;
                    if (remaining <= TimeSpan.Zero)
                    {
                        _expired = true;
                        Trace.WriteLine($"[HumanInputGuard] 键鼠屏蔽已达到上限 {_maxDuration.TotalSeconds:0.###} 秒，强制解除并退出。");
                        break;
                    }

                    InputRequest request;
                    bool received;
                    try
                    {
                        // 带超时等待输入请求，这样没有请求时也能按时执行兜底解除。
                        received = _requests.TryTake(out request, remaining);
                    }
                    catch (InvalidOperationException)
                    {
                        // End 已 CompleteAdding 且队列为空。
                        break;
                    }

                    if (!received)
                    {
                        if (_requests.IsCompleted)
                        {
                            // End 已请求结束，且没有剩余请求。
                            break;
                        }

                        // 等待超时。
                        _expired = true;
                        Trace.WriteLine($"[HumanInputGuard] 键鼠屏蔽已达到上限 {_maxDuration.TotalSeconds:0.###} 秒，强制解除并退出。");
                        break;
                    }

                    if (_ending)
                    {
                        // End 已请求结束，不再执行新输入，交给 finally 统一失败。
                        request.Fail(new ObjectDisposedException(nameof(HumanInputGuard)));
                        break;
                    }

                    try
                    {
                        request.Run();
                    }
                    catch (Exception ex)
                    {
                        request.Fail(ex);
                    }
                }
            }
            catch (Exception ex)
            {
                // 守卫线程内部的意外异常不应该让调用方永久卡在 Begin/RunInput/End，
                // 但屏蔽状态仍必须在 finally 中解除。
                Trace.WriteLine($"[HumanInputGuard] 守卫线程异常：{ex}");
            }
            finally
            {
                lock (_stateLock)
                {
                    _ending = true;
                    if (!_requests.IsAddingCompleted)
                    {
                        _requests.CompleteAdding();
                    }
                }

                if (acquired)
                {
                    if (!BlockInput(false))
                    {
                        Trace.WriteLine($"[HumanInputGuard] BlockInput(false) 失败，Win32Error={Marshal.GetLastWin32Error()}。" +
                                        "输入可能已被 Ctrl+Alt+Del/系统清理，或线程状态异常。");
                    }
                }

                _blocked = false;

                // 清空尚未执行的请求，避免调用方永远等待。
                var failException = _expired
                    ? (Exception)new TimeoutException("键鼠屏蔽守卫已超时解除。")
                    : new ObjectDisposedException(nameof(HumanInputGuard));
                while (_requests.TryTake(out var pending))
                {
                    pending.Fail(failException);
                }

                _ready.Set(); // 启动阶段异常时也要唤醒 Begin
                Interlocked.Exchange(ref _activeGuards, 0);
                _exited.Set();
            }
        }

        private sealed class InputRequest
        {
            private readonly Action _input;
            private readonly TaskCompletionSource<bool> _completion =
                new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            public Task Completion => _completion.Task;

            public InputRequest(Action input)
            {
                _input = input;
            }

            public void Run()
            {
                _input();
                _completion.TrySetResult(true);
            }

            public void Fail(Exception exception)
            {
                _completion.TrySetException(exception);
            }
        }
    }
}
