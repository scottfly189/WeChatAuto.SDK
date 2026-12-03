# StreamApi

All URIs are relative to *http://localhost*

| Method | HTTP request | Description |
|------------- | ------------- | -------------|
| [**streamStreamMessages**](StreamApi.md#streamStreamMessages) | **GET** /api/v1/stream/messages | 订阅新消息（SSE 长连接，仅 VIP）：一条连接覆盖全部运行中的微信号。 |


<a id="streamStreamMessages"></a>
# **streamStreamMessages**
> String streamStreamMessages(whitelist, peers)

订阅新消息（SSE 长连接，仅 VIP）：一条连接覆盖全部运行中的微信号。

Server-Sent Events。事件：hello（连接基线，含各账号 max_sort_seq 与白名单）/ messages（新消息）/ policy（白名单变化，无需重连）/ ping（15 秒心跳）/ error。推送只是门铃，断线后应用 /database/messages/new 按 cursor 补拉。

### Example
```java
// Import classes:
import com.wechatauto.client.ApiClient;
import com.wechatauto.client.ApiException;
import com.wechatauto.client.Configuration;
import com.wechatauto.client.auth.*;
import com.wechatauto.client.models.*;
import com.wechatauto.client.api.StreamApi;

public class Example {
  public static void main(String[] args) {
    ApiClient defaultClient = Configuration.getDefaultApiClient();
    defaultClient.setBasePath("http://localhost");
    
    // Configure API key authorization: ApiKey
    ApiKeyAuth ApiKey = (ApiKeyAuth) defaultClient.getAuthentication("ApiKey");
    ApiKey.setApiKey("YOUR API KEY");
    // Uncomment the following line to set a prefix for the API key, e.g. "Token" (defaults to null)
    //ApiKey.setApiKeyPrefix("Token");

    StreamApi apiInstance = new StreamApi(defaultClient);
    String whitelist = "auto"; // String | auto（默认）= 存在 client_sessions 表就按 Tag='reply' 过滤，否则推全部；true = 强制白名单；false = 推全部。
    String peers = "peers_example"; // String | 逗号分隔的 chat_username（好友 wxid 或 xxx@chatroom），直接用 URL 给白名单、不需要建表，对所有账号生效。连接时固定快照，改名单必须重连；要热更新请用业务表（会下发 policy 事件）。
    try {
      String result = apiInstance.streamStreamMessages(whitelist, peers);
      System.out.println(result);
    } catch (ApiException e) {
      System.err.println("Exception when calling StreamApi#streamStreamMessages");
      System.err.println("Status code: " + e.getCode());
      System.err.println("Reason: " + e.getResponseBody());
      System.err.println("Response headers: " + e.getResponseHeaders());
      e.printStackTrace();
    }
  }
}
```

### Parameters

| Name | Type | Description  | Notes |
|------------- | ------------- | ------------- | -------------|
| **whitelist** | **String**| auto（默认）&#x3D; 存在 client_sessions 表就按 Tag&#x3D;&#39;reply&#39; 过滤，否则推全部；true &#x3D; 强制白名单；false &#x3D; 推全部。 | [optional] [default to auto] |
| **peers** | **String**| 逗号分隔的 chat_username（好友 wxid 或 xxx@chatroom），直接用 URL 给白名单、不需要建表，对所有账号生效。连接时固定快照，改名单必须重连；要热更新请用业务表（会下发 policy 事件）。 | [optional] |

### Return type

**String**

### Authorization

[ApiKey](../README.md#ApiKey)

### HTTP request headers

 - **Content-Type**: Not defined
 - **Accept**: text/event-stream

### HTTP response details
| Status code | Description | Response headers |
|-------------|-------------|------------------|
| **200** | SSE 事件流：text/event-stream |  -  |

