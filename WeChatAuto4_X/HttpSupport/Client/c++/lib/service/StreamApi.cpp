#include "StreamApi.h"

using namespace Tiny;



        Response<
            std::string
        >
        StreamApi::
        streamStreamMessages(
            
            std::string whitelist
            , 
            
            std::string peers
            
        )
        {
            std::string url = basepath + "/api/v1/stream/messages"; //


            // Headers  | 

            // Query    | whitelist peers 
            addQueryParam("whitelist",whitelist);
            addQueryParam("peers",peers);

            // Form     | 





            std::string payload = "";
            // Send Request
            // METHOD | GET
            // Body     | 
            int httpCode = sendRequest(url, "GET", reinterpret_cast<uint8_t*>(&payload[0]), payload.length());

            // Handle Request
            String output = getResponseBody();
            std::string output_string = output.c_str();



            bourne::json jsonPayload(output_string);
            std::string obj;
            jsonToValue(&obj, jsonPayload, "std::string");



            Response<std::string> response(obj, httpCode);
            return response;
        }



