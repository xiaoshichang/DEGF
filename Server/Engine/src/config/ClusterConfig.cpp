#include "config/ClusterConfig.h"

#include <boost/json.hpp>

#include <filesystem>
#include <fstream>
#include <sstream>
#include <stdexcept>

namespace de::server::engine::config
{
	namespace
	{
		namespace json = boost::json;
		constexpr std::string_view kCanonicalGmServerId = "GM";

		std::string GetString(const json::object& object, std::string_view key)
		{
			return json::value_to<std::string>(object.at(key));
		}

		int GetInt(const json::object& object, std::string_view key)
		{
			return json::value_to<int>(object.at(key));
		}

		bool GetBool(const json::object& object, std::string_view key)
		{
			return object.at(key).as_bool();
		}

		bool GetBoolOrDefault(const json::object& object, std::string_view key, bool defaultValue)
		{
			const json::value* value = object.if_contains(key);
			if (value == nullptr)
			{
				return defaultValue;
			}

			return value->as_bool();
		}

		bool GetLoggingEnableFile(const json::object& object)
		{
			if (const json::value* value = object.if_contains("EnableFile"))
			{
				return value->as_bool();
			}

			return GetBoolOrDefault(object, "enableFile", true);
		}

		std::uint16_t GetUInt16(const json::object& object, std::string_view key)
		{
			const auto value = json::value_to<std::uint64_t>(object.at(key));
			if (value > 65535)
			{
				throw std::invalid_argument("Config port is out of range: " + std::string(key));
			}
			return static_cast<std::uint16_t>(value);
		}

		std::uint16_t GetUInt16OrDefault(const json::object& object, std::string_view key, std::uint16_t defaultValue)
		{
			const json::value* value = object.if_contains(key);
			if (value == nullptr)
			{
				return defaultValue;
			}

			return static_cast<std::uint16_t>(json::value_to<std::uint64_t>(*value));
		}

		EndpointConfig ParseEndpointConfig(const json::object& object)
		{
			return EndpointConfig{
				GetString(object, "host"),
				GetUInt16(object, "port")
			};
		}

		NetworkConfig ParseNetworkConfig(const json::object& object)
		{
			return NetworkConfig{
				ParseEndpointConfig(object.at("listenEndpoint").as_object())
			};
		}

		TelnetConfig ParseTelnetConfig(const json::object& object)
		{
			return TelnetConfig{
				GetUInt16OrDefault(object, "port", static_cast<std::uint16_t>(0))
			};
		}

		HttpConfig ParseHttpConfig(const json::object& object)
		{
			return HttpConfig{
				ParseEndpointConfig(object.at("listenEndpoint").as_object())
			};
		}

		GMConfig ParseGMConfig(const json::object& object)
		{
			return GMConfig{
				ParseNetworkConfig(object.at("innerNetwork").as_object()),
				ParseNetworkConfig(object.at("controlNetwork").as_object()),
				object.if_contains("http") != nullptr ? ParseHttpConfig(object.at("http").as_object()) : HttpConfig{},
				object.if_contains("telnet") != nullptr ? ParseTelnetConfig(object.at("telnet").as_object()) : TelnetConfig{}
			};
		}

		GateConfig ParseGateConfig(const json::object& object)
		{
			const auto& clientNetwork = object.at("clientNetwork").as_object();
			const auto publicEndpoint = ParseEndpointConfig(clientNetwork.at("publicEndpoint").as_object());
			if (publicEndpoint.host.empty() || publicEndpoint.host == "0.0.0.0" || publicEndpoint.host == "::" || publicEndpoint.port == 0)
			{
				throw std::invalid_argument("Gate clientNetwork.publicEndpoint must be a client-reachable address.");
			}
			return GateConfig{
				ParseNetworkConfig(object.at("innerNetwork").as_object()),
				{ ParseEndpointConfig(clientNetwork.at("listenEndpoint").as_object()), publicEndpoint },
				object.if_contains("telnet") != nullptr ? ParseTelnetConfig(object.at("telnet").as_object()) : TelnetConfig{}
			};
		}

		LoginConfig ParseLoginConfig(const json::object& object)
		{
			LoginConfig result{
				ParseNetworkConfig(object.at("innerNetwork").as_object()),
				ParseHttpConfig(object.at("http").as_object()),
				object.if_contains("telnet") != nullptr ? ParseTelnetConfig(object.at("telnet").as_object()) : TelnetConfig{},
				GetString(object, "gateSelection"),
				GetInt(object, "requestTimeoutMs")
			};
			if (result.gateSelection != "Random" || result.requestTimeoutMs <= 0
				|| result.innerNetwork.listenEndpoint.port == 0 || result.http.listenEndpoint.port == 0)
			{
				throw std::invalid_argument("Invalid Login configuration: Random selection and positive timeout/ports are required.");
			}
			return result;
		}

		GameConfig ParseGameConfig(const json::object& object)
		{
			return GameConfig{
				ParseNetworkConfig(object.at("innerNetwork").as_object()),
				object.if_contains("telnet") != nullptr ? ParseTelnetConfig(object.at("telnet").as_object()) : TelnetConfig{}
			};
		}
	}

	ClusterConfig LoadClusterConfig(const std::string& configPath)
	{
		std::ifstream stream(configPath);
		if (!stream.is_open())
		{
			throw std::runtime_error("Failed to open config file: " + configPath);
		}

		std::ostringstream buffer;
		buffer << stream.rdbuf();
		const auto jsonValue = json::parse(buffer.str());
		const auto& root = jsonValue.as_object();

		ClusterConfig clusterConfig;
		clusterConfig.env = EnvConfig{
			GetString(root.at("env").as_object(), "id"),
			GetString(root.at("env").as_object(), "environment")
		};
		const auto logRoot = std::filesystem::path(configPath).parent_path()
			/ std::filesystem::u8path(GetString(root.at("logging").as_object(), "rootDir"));
		clusterConfig.logging = LoggingConfig{
			logRoot.lexically_normal().string(),
			GetString(root.at("logging").as_object(), "minLevel"),
			GetInt(root.at("logging").as_object(), "flushIntervalMs"),
			GetLoggingEnableFile(root.at("logging").as_object()),
			GetBool(root.at("logging").as_object(), "rotateDaily"),
			GetInt(root.at("logging").as_object(), "maxFileSizeMB"),
			GetInt(root.at("logging").as_object(), "maxRetainedFiles")
		};
		if (const auto* performance = root.if_contains("performance"))
		{
			const auto& settings = performance->as_object();
			clusterConfig.performance.enabled = GetBoolOrDefault(settings, "enabled", true);
			if (settings.if_contains("outputDir"))
			{
				clusterConfig.performance.outputDir = GetString(settings, "outputDir");
				if (clusterConfig.performance.outputDir.empty())
				{
					throw std::invalid_argument("performance.outputDir must not be empty.");
				}
			}
		}
		clusterConfig.kcp = KcpConfig{
			GetInt(root.at("kcp").as_object(), "mtu"),
			GetInt(root.at("kcp").as_object(), "sndwnd"),
			GetInt(root.at("kcp").as_object(), "rcvwnd"),
			GetBool(root.at("kcp").as_object(), "nodelay"),
			GetInt(root.at("kcp").as_object(), "intervalMs"),
			GetInt(root.at("kcp").as_object(), "fastResend"),
			GetBool(root.at("kcp").as_object(), "noCongestionWindow"),
			GetInt(root.at("kcp").as_object(), "minRtoMs"),
			GetInt(root.at("kcp").as_object(), "deadLinkCount"),
			GetBool(root.at("kcp").as_object(), "streamMode")
		};
		clusterConfig.managed = ManagedConfig{
			GetString(root.at("managed").as_object(), "frameworkDll"),
			GetString(root.at("managed").as_object(), "gameplayDll")
		};
		clusterConfig.gm = ParseGMConfig(root.at("gm").as_object());
		clusterConfig.login = ParseLoginConfig(root.at("login").as_object());
		const auto& admission = root.at("clientAdmission").as_object();
		clusterConfig.clientAdmission = ClientAdmissionConfig{
			GetInt(admission, "reservationTtlMs"), GetInt(admission, "loginTimeoutMs"), GetInt(admission, "maxPendingPerGate")
		};
		if (clusterConfig.clientAdmission.reservationTtlMs <= 0 || clusterConfig.clientAdmission.loginTimeoutMs <= 0
			|| clusterConfig.clientAdmission.maxPendingPerGate <= 0)
		{
			throw std::invalid_argument("Client admission timeouts and capacity must be positive.");
		}

		for (const auto& [serverId, gateConfig] : root.at("gate").as_object())
		{
			clusterConfig.gate.emplace(std::string(serverId), ParseGateConfig(gateConfig.as_object()));
		}

		for (const auto& [serverId, gameConfig] : root.at("game").as_object())
		{
			clusterConfig.game.emplace(std::string(serverId), ParseGameConfig(gameConfig.as_object()));
		}
		if (clusterConfig.gate.empty() || clusterConfig.game.empty())
		{
			throw std::invalid_argument("At least one Gate and one Game are required.");
		}
		for (const auto& [serverId, gateConfig] : clusterConfig.gate)
		{
			(void)gateConfig;
			if (IsGmServerId(serverId) || IsLoginServerId(serverId) || clusterConfig.game.count(serverId) != 0)
			{
				throw std::invalid_argument("Duplicate or reserved server ID: " + serverId);
			}
		}
		for (const auto& [serverId, gameConfig] : clusterConfig.game)
		{
			(void)gameConfig;
			if (IsGmServerId(serverId) || IsLoginServerId(serverId))
			{
				throw std::invalid_argument("Reserved server ID: " + serverId);
			}
		}

		return clusterConfig;
	}

	std::string_view GetCanonicalGmServerId()
	{
		return kCanonicalGmServerId;
	}

	bool IsGmServerId(std::string_view serverId)
	{
		return serverId == "gm" || serverId == kCanonicalGmServerId;
	}

	std::string_view GetCanonicalLoginServerId()
	{
		return "Login";
	}

	bool IsLoginServerId(std::string_view serverId)
	{
		return serverId == GetCanonicalLoginServerId();
	}

	const GateConfig* FindGateConfig(const ClusterConfig& clusterConfig, std::string_view serverId)
	{
		const auto iterator = clusterConfig.gate.find(std::string(serverId));
		return iterator == clusterConfig.gate.end() ? nullptr : &iterator->second;
	}

	const GameConfig* FindGameConfig(const ClusterConfig& clusterConfig, std::string_view serverId)
	{
		const auto iterator = clusterConfig.game.find(std::string(serverId));
		return iterator == clusterConfig.game.end() ? nullptr : &iterator->second;
	}
}
