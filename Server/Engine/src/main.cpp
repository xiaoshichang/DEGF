#include "config/ClusterConfig.h"
#include "core/Logger.h"
#include "server/game/GameServer.h"
#include "server/gate/GateServer.h"
#include "server/login/LoginServer.h"
#include "server/gm/GMServer.h"

#include <exception>
#include <iostream>
#include <memory>
#include <string>

#ifdef _WIN32
#include <Windows.h>
#endif

namespace
{
#ifdef _WIN32
	class ServerConsole
	{
	public:
		ServerConsole()
		{
			// The cluster launcher owns the console title, including the demo prefix used for tiling.
			// Quick Edit selection blocks synchronous console writes on the server thread.
			if (::GetConsoleMode(input_, &originalMode_) && (originalMode_ & ENABLE_QUICK_EDIT_MODE) != 0)
			{
				changed_ = ::SetConsoleMode(input_, (originalMode_ | ENABLE_EXTENDED_FLAGS) & ~ENABLE_QUICK_EDIT_MODE) != FALSE;
			}
		}

		~ServerConsole()
		{
			if (changed_)
			{
				::SetConsoleMode(input_, originalMode_ | ENABLE_EXTENDED_FLAGS);
			}
		}

	private:
		HANDLE input_ = ::GetStdHandle(STD_INPUT_HANDLE);
		DWORD originalMode_ = 0;
		bool changed_ = false;
	};
#endif

	std::unique_ptr<de::server::engine::ServerBase> CreateServer(
		const de::server::engine::config::ClusterConfig& clusterConfig,
		const std::string& configPath,
		const std::string& serverId
	)
	{
		using namespace de::server::engine;

		if (config::IsGmServerId(serverId))
		{
			return std::make_unique<GMServer>(serverId, configPath, clusterConfig);
		}
		if (config::IsLoginServerId(serverId))
		{
			return std::make_unique<LoginServer>(serverId, configPath, clusterConfig);
		}

		if (const auto* gateConfig = config::FindGateConfig(clusterConfig, serverId))
		{
			(void)gateConfig;
			return std::make_unique<GateServer>(serverId, configPath, clusterConfig);
		}

		if (const auto* gameConfig = config::FindGameConfig(clusterConfig, serverId))
		{
			(void)gameConfig;
			return std::make_unique<GameServer>(serverId, configPath, clusterConfig);
		}

		return nullptr;
	}
}

int main(int argc, char* argv[])
{
	if (argc != 3)
	{
		std::cerr << "Usage: DEServer.exe {path to config} {server-id}" << std::endl;
		return 1;
	}

	try
	{
		const std::string configPath = argv[1];
		std::string serverId = argv[2];
		if (de::server::engine::config::IsGmServerId(serverId))
		{
			serverId = std::string(de::server::engine::config::GetCanonicalGmServerId());
		}
#ifdef _WIN32
		const ServerConsole console;
#endif

		const auto clusterConfig = de::server::engine::config::LoadClusterConfig(configPath);
		de::server::engine::Logger::Init(serverId, clusterConfig.logging);

		auto server = CreateServer(clusterConfig, configPath, serverId);
		if (server == nullptr)
		{
			de::server::engine::Logger::Error("Main", "Unknown server-id: " + serverId);
			return 1;
		}

		de::server::engine::Logger::Info("Main", "Starting server.");
		server->Init();
		server->Run();
		server->Uninit();
		de::server::engine::Logger::Info("Main", "Server stopped.");
		return 0;
	}
	catch (const std::exception& exception)
	{
		std::cerr << "DEServer failed: " << exception.what() << std::endl;
		return 1;
	}
}
