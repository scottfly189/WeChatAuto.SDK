# \StreamApi

All URIs are relative to *http://localhost*

Method | HTTP request | Description
------------- | ------------- | -------------
[**stream_stream_messages**](StreamApi.md#stream_stream_messages) | **GET** /api/v1/stream/messages | 订阅新消息（SSE 长连接，仅 VIP）：一条连接覆盖全部运行中的微信号。



## stream_stream_messages

> String stream_stream_messages(whitelist, peers)
订阅新消息（SSE 长连接，仅 VIP）：一条连接覆盖全部运行中的微信号。

Server-Sent Events。事件：hello（连接基线，含各账号 max_sort_seq 与白名单）/ messages（新消息）/ policy（白名单变化，无需重连）/ ping（15 秒心跳）/ error。推送只是门铃，断线后应用 /database/messages/new 按 cursor 补拉。

### Parameters


Name | Type | Description  | Required | Notes
------------- | ------------- | ------------- | ------------- | -------------
**whitelist** | Option<**String**> | auto（默认）= 存在 client_sessions 表就按 Tag='reply' 过滤，否则推全部；true = 强制白名单；false = 推全部。 |  |[default to auto]
**peers** | Option<**String**> | 逗号分隔的 chat_username（好友 wxid 或 xxx@chatroom），直接用 URL 给白名单、不需要建表，对所有账号生效。连接时固定快照，改名单必须重连；要热更新请用业务表（会下发 policy 事件）。 |  |

### Return type

**String**

### Authorization

[ApiKey](../README.md#ApiKey)

### HTTP request headers

- **Content-Type**: Not defined
- **Accept**: text/event-stream

[[Back to top]](#) [[Back to API list]](../README.md#documentation-for-api-endpoints) [[Back to Model list]](../README.md#documentation-for-models) [[Back to README]](../README.md)

