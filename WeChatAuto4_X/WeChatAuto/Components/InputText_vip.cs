using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Tools;
using FlaUI.UIA3;
using System;
using System.Threading.Tasks;
using WeChatAuto.Extentions;
using WeChatAuto.Utils;

namespace WeChatAuto.Components
{
	/// <summary>
	/// 增量（VIP）：把待发送文本放进微信“当前聊天窗口”的输入编辑框，不点击发送。
	/// 不改动既有发送/输入逻辑；仅供宿主侧销售助理等场景调用。
	/// </summary>
	public partial class Sender
	{
		/// <summary>
		/// 把文本写入当前聊天窗口的输入框（不发送，由用户自行修改/发送）。
		/// 不接收昵称/群名：只作用于当前会话。
		/// </summary>
		/// <param name="message">要放进输入框的消息内容。</param>
		/// <returns>写入成功返回 true；当前会话不可聊天或找不到输入框返回 false。</returns>
		public async Task<bool> SetCurrentInputText(string message)
		{
			if (string.IsNullOrWhiteSpace(message)) return false;
			this._Client.OpenWindow();
			try
			{
				return await WeChatInvoker.Call((automation, text) => SetCurrentInputTextCore(automation, text), message);
			}
			catch (Exception ex)
			{
				_logger.Warn($"写入当前聊天输入框失败：{ex.Message}");
				return false;
			}
		}

		internal bool SetCurrentInputTextCore(UIA3Automation automation, string message)
		{
			// 只在可聊天的当前会话里操作，避免把文本写进不可聊天的页面。
			var chatInfo = _Client.ChatContent.ChatHeader.GetTitleCore(automation);
			if (!chatInfo.CanTalk()) return false;

			// 直接在主窗口下按 Sender 同款标识定位当前聊天输入框。
			// 旧版通过 chat_message_page 的 XPath 查找；这里用 _Client.MainWindow 直接找 Edit。
			var editResult = Retry.WhileNull(
				() => _Client.MainWindow.FindFirstDescendant(cf =>
					cf.ByAutomationId("chat_input_field")
						.And(cf.ByClassName("mmui::ChatInputField"))
						.And(cf.ByControlType(ControlType.Edit))),
				TimeSpan.FromSeconds(2), TimeSpan.FromMilliseconds(200));
			if (!editResult.Success || editResult.Result == null) return false;

			var textBox = editResult.Result.AsTextBox();
			if (textBox == null) return false;

			_Client.MainWindow.Focus();
			textBox.Focus();
			// 直接赋值，不触发回车；用户可在输入框里继续改。
			textBox.Text = message;
			return true;
		}
	}

	public partial class WeChatClient
	{
		/// <summary>
		/// 把待发送文本放进当前聊天窗口的输入编辑框（不发送）。
		/// </summary>
		/// <param name="message">消息内容本身，不需要昵称/群名（作用于当前会话）。</param>
		public async Task<bool> SetCurrentChatInputText(string message)
			=> await this.ChatContent.Sender.SetCurrentInputText(message);
	}
}
