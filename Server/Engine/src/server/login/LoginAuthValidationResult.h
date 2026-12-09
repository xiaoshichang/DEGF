#pragma once

#include <string>

namespace de::server::engine
{
	struct LoginAuthValidationResult
	{
		bool IsSuccess = false;
		int StatusCode = 503;
		std::string Error;
		std::string GateServerId;
		std::string Account;
	};
}
