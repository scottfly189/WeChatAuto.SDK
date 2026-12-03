# \StreamAPI

All URIs are relative to *http://localhost*

Method | HTTP request | Description
------------- | ------------- | -------------
[**StreamStreamMessages**](StreamAPI.md#StreamStreamMessages) | **Get** /api/v1/stream/messages | 订阅新消息（SSE 长连接，仅 VIP）：一条连接覆盖全部运行中的微信号。



## StreamStreamMessages

> string StreamStreamMessages(ctx).Whitelist(whitelist).Peers(peers).Execute()

订阅新消息（SSE 长连接，仅 VIP）：一条连接覆盖全部运行中的微信号。



### Example

```go
package main

import (
	"context"
	"fmt"
	"os"
	openapiclient "github.com/GIT_USER_ID/GIT_REPO_ID"
)

func main() {
	whitelist := "whitelist_example" // string | auto（默认）= 存在 client_sessions 表就按 Tag='reply' 过滤，否则推全部；true = 强制白名单；false = 推全部。 (optional) (default to "auto")
	peers := "peers_example" // string | 逗号分隔的 chat_username（好友 wxid 或 xxx@chatroom），直接用 URL 给白名单、不需要建表，对所有账号生效。连接时固定快照，改名单必须重连；要热更新请用业务表（会下发 policy 事件）。 (optional)

	configuration := openapiclient.NewConfiguration()
	apiClient := openapiclient.NewAPIClient(configuration)
	resp, r, err := apiClient.StreamAPI.StreamStreamMessages(context.Background()).Whitelist(whitelist).Peers(peers).Execute()
	if err != nil {
		fmt.Fprintf(os.Stderr, "Error when calling `StreamAPI.StreamStreamMessages``: %v\n", err)
		fmt.Fprintf(os.Stderr, "Full HTTP response: %v\n", r)
	}
	// response from `StreamStreamMessages`: string
	fmt.Fprintf(os.Stdout, "Response from `StreamAPI.StreamStreamMessages`: %v\n", resp)
}
```

### Path Parameters



### Other Parameters

Other parameters are passed through a pointer to a apiStreamStreamMessagesRequest struct via the builder pattern


Name | Type | Description  | Notes
------------- | ------------- | ------------- | -------------
 **whitelist** | **string** | auto（默认）&#x3D; 存在 client_sessions 表就按 Tag&#x3D;&#39;reply&#39; 过滤，否则推全部；true &#x3D; 强制白名单；false &#x3D; 推全部。 | [default to &quot;auto&quot;]
 **peers** | **string** | 逗号分隔的 chat_username（好友 wxid 或 xxx@chatroom），直接用 URL 给白名单、不需要建表，对所有账号生效。连接时固定快照，改名单必须重连；要热更新请用业务表（会下发 policy 事件）。 | 

### Return type

**string**

### Authorization

[ApiKey](../README.md#ApiKey)

### HTTP request headers

- **Content-Type**: Not defined
- **Accept**: text/event-stream

[[Back to top]](#) [[Back to API list]](../README.md#documentation-for-api-endpoints)
[[Back to Model list]](../README.md#documentation-for-models)
[[Back to README]](../README.md)

