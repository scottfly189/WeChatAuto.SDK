# wechatauto.StreamApi

All URIs are relative to *http://localhost*

Method | HTTP request | Description
------------- | ------------- | -------------
[**stream_stream_messages**](StreamApi.md#stream_stream_messages) | **GET** /api/v1/stream/messages | 订阅新消息（SSE 长连接，仅 VIP）：一条连接覆盖全部运行中的微信号。


# **stream_stream_messages**
> str stream_stream_messages(whitelist=whitelist, peers=peers)

订阅新消息（SSE 长连接，仅 VIP）：一条连接覆盖全部运行中的微信号。

Server-Sent Events。事件：hello（连接基线，含各账号 max_sort_seq 与白名单）/ messages（新消息）/ policy（白名单变化，无需重连）/ ping（15 秒心跳）/ error。推送只是门铃，断线后应用 /database/messages/new 按 cursor 补拉。

### Example

* Api Key Authentication (ApiKey):

```python
import wechatauto
from wechatauto.rest import ApiException
from pprint import pprint

# Defining the host is optional and defaults to http://localhost
# See configuration.py for a list of all supported configuration parameters.
configuration = wechatauto.Configuration(
    host = "http://localhost"
)

# The client must configure the authentication and authorization parameters
# in accordance with the API server security policy.
# Examples for each auth method are provided below, use the example that
# satisfies your auth use case.

# Configure API key authorization: ApiKey
configuration.api_key['ApiKey'] = os.environ["API_KEY"]

# Uncomment below to setup prefix (e.g. Bearer) for API key, if needed
# configuration.api_key_prefix['ApiKey'] = 'Bearer'

# Enter a context with an instance of the API client
with wechatauto.ApiClient(configuration) as api_client:
    # Create an instance of the API class
    api_instance = wechatauto.StreamApi(api_client)
    whitelist = 'auto' # str | auto（默认）= 存在 client_sessions 表就按 Tag='reply' 过滤，否则推全部；true = 强制白名单；false = 推全部。 (optional) (default to 'auto')
    peers = 'peers_example' # str | 逗号分隔的 chat_username（好友 wxid 或 xxx@chatroom），直接用 URL 给白名单、不需要建表，对所有账号生效。连接时固定快照，改名单必须重连；要热更新请用业务表（会下发 policy 事件）。 (optional)

    try:
        # 订阅新消息（SSE 长连接，仅 VIP）：一条连接覆盖全部运行中的微信号。
        api_response = api_instance.stream_stream_messages(whitelist=whitelist, peers=peers)
        print("The response of StreamApi->stream_stream_messages:\n")
        pprint(api_response)
    except Exception as e:
        print("Exception when calling StreamApi->stream_stream_messages: %s\n" % e)
```



### Parameters


Name | Type | Description  | Notes
------------- | ------------- | ------------- | -------------
 **whitelist** | **str**| auto（默认）&#x3D; 存在 client_sessions 表就按 Tag&#x3D;&#39;reply&#39; 过滤，否则推全部；true &#x3D; 强制白名单；false &#x3D; 推全部。 | [optional] [default to &#39;auto&#39;]
 **peers** | **str**| 逗号分隔的 chat_username（好友 wxid 或 xxx@chatroom），直接用 URL 给白名单、不需要建表，对所有账号生效。连接时固定快照，改名单必须重连；要热更新请用业务表（会下发 policy 事件）。 | [optional] 

### Return type

**str**

### Authorization

[ApiKey](../README.md#ApiKey)

### HTTP request headers

 - **Content-Type**: Not defined
 - **Accept**: text/event-stream

### HTTP response details

| Status code | Description | Response headers |
|-------------|-------------|------------------|
**200** | SSE 事件流：text/event-stream |  -  |

[[Back to top]](#) [[Back to API list]](../README.md#documentation-for-api-endpoints) [[Back to Model list]](../README.md#documentation-for-models) [[Back to README]](../README.md)

