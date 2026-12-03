# WeChatAuto.Client.Api.StreamApi

All URIs are relative to *http://localhost*

| Method | HTTP request | Description |
|--------|--------------|-------------|
| [**StreamStreamMessages**](StreamApi.md#streamstreammessages) | **GET** /api/v1/stream/messages | 订阅新消息（SSE 长连接，仅 VIP）：一条连接覆盖全部运行中的微信号。 |

<a id="streamstreammessages"></a>
# **StreamStreamMessages**
> string StreamStreamMessages (string? whitelist = null, string? peers = null)

订阅新消息（SSE 长连接，仅 VIP）：一条连接覆盖全部运行中的微信号。

Server-Sent Events。事件：hello（连接基线，含各账号 max_sort_seq 与白名单）/ messages（新消息）/ policy（白名单变化，无需重连）/ ping（15 秒心跳）/ error。推送只是门铃，断线后应用 /database/messages/new 按 cursor 补拉。

### Example
```csharp
using System.Collections.Generic;
using System.Diagnostics;
using System.Net.Http;
using WeChatAuto.Client.Api;
using WeChatAuto.Client.Client;
using WeChatAuto.Client.Model;

namespace Example
{
    public class StreamStreamMessagesExample
    {
        public static void Main()
        {
            Configuration config = new Configuration();
            config.BasePath = "http://localhost";
            // Configure API key authorization: ApiKey
            config.AddApiKey("X-API-Key", "YOUR_API_KEY");
            // Uncomment below to setup prefix (e.g. Bearer) for API key, if needed
            // config.AddApiKeyPrefix("X-API-Key", "Bearer");

            // create instances of HttpClient, HttpClientHandler to be reused later with different Api classes
            HttpClient httpClient = new HttpClient();
            HttpClientHandler httpClientHandler = new HttpClientHandler();
            var apiInstance = new StreamApi(httpClient, config, httpClientHandler);
            var whitelist = "\"auto\"";  // string? | auto（默认）= 存在 client_sessions 表就按 Tag='reply' 过滤，否则推全部；true = 强制白名单；false = 推全部。 (optional)  (default to "auto")
            var peers = "peers_example";  // string? | 逗号分隔的 chat_username（好友 wxid 或 xxx@chatroom），直接用 URL 给白名单、不需要建表，对所有账号生效。连接时固定快照，改名单必须重连；要热更新请用业务表（会下发 policy 事件）。 (optional) 

            try
            {
                // 订阅新消息（SSE 长连接，仅 VIP）：一条连接覆盖全部运行中的微信号。
                string result = apiInstance.StreamStreamMessages(whitelist, peers);
                Debug.WriteLine(result);
            }
            catch (ApiException  e)
            {
                Debug.Print("Exception when calling StreamApi.StreamStreamMessages: " + e.Message);
                Debug.Print("Status Code: " + e.ErrorCode);
                Debug.Print(e.StackTrace);
            }
        }
    }
}
```

#### Using the StreamStreamMessagesWithHttpInfo variant
This returns an ApiResponse object which contains the response data, status code and headers.

```csharp
try
{
    // 订阅新消息（SSE 长连接，仅 VIP）：一条连接覆盖全部运行中的微信号。
    ApiResponse<string> response = apiInstance.StreamStreamMessagesWithHttpInfo(whitelist, peers);
    Debug.Write("Status Code: " + response.StatusCode);
    Debug.Write("Response Headers: " + response.Headers);
    Debug.Write("Response Body: " + response.Data);
}
catch (ApiException e)
{
    Debug.Print("Exception when calling StreamApi.StreamStreamMessagesWithHttpInfo: " + e.Message);
    Debug.Print("Status Code: " + e.ErrorCode);
    Debug.Print(e.StackTrace);
}
```

### Parameters

| Name | Type | Description | Notes |
|------|------|-------------|-------|
| **whitelist** | **string?** | auto（默认）&#x3D; 存在 client_sessions 表就按 Tag&#x3D;&#39;reply&#39; 过滤，否则推全部；true &#x3D; 强制白名单；false &#x3D; 推全部。 | [optional] [default to &quot;auto&quot;] |
| **peers** | **string?** | 逗号分隔的 chat_username（好友 wxid 或 xxx@chatroom），直接用 URL 给白名单、不需要建表，对所有账号生效。连接时固定快照，改名单必须重连；要热更新请用业务表（会下发 policy 事件）。 | [optional]  |

### Return type

**string**

### Authorization

[ApiKey](../README.md#ApiKey)

### HTTP request headers

 - **Content-Type**: Not defined
 - **Accept**: text/event-stream


### HTTP response details
| Status code | Description | Response headers |
|-------------|-------------|------------------|
| **200** | SSE 事件流：text/event-stream |  -  |

[[Back to top]](#) [[Back to API list]](../README.md#documentation-for-api-endpoints) [[Back to Model list]](../README.md#documentation-for-models) [[Back to README]](../README.md)

