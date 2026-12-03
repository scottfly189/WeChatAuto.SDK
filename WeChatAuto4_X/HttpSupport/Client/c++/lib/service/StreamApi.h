#ifndef TINY_CPP_CLIENT_StreamApi_H_
#define TINY_CPP_CLIENT_StreamApi_H_


#include "Response.h"
#include "Arduino.h"
#include "Service.h"
#include "Helpers.h"
#include <list>


namespace Tiny {

/**
 *  Class 
 * Generated with openapi::tiny-cpp-client
 */

class StreamApi : public Service {
public:
    StreamApi() = default;

    virtual ~StreamApi();

    /**
    * 订阅新消息（SSE 长连接，仅 VIP）：一条连接覆盖全部运行中的微信号。.
    *
    * Server-Sent Events。事件：hello（连接基线，含各账号 max_sort_seq 与白名单）/ messages（新消息）/ policy（白名单变化，无需重连）/ ping（15 秒心跳）/ error。推送只是门铃，断线后应用 /database/messages/new 按 cursor 补拉。
    * \param whitelist auto（默认）= 存在 client_sessions 表就按 Tag='reply' 过滤，否则推全部；true = 强制白名单；false = 推全部。
    * \param peers 逗号分隔的 chat_username（好友 wxid 或 xxx@chatroom），直接用 URL 给白名单、不需要建表，对所有账号生效。连接时固定快照，改名单必须重连；要热更新请用业务表（会下发 policy 事件）。
    */
    Response<
                std::string
        >
    streamStreamMessages(
            
            std::string whitelist
            , 
            
            std::string peers
            
    );
}; 

} 

#endif /* TINY_CPP_CLIENT_StreamApi_H_ */