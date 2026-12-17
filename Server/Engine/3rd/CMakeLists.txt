# Vendored third-party dependencies are built or exposed from local source only.

###############################
# Shared Prerequisites
###############################
find_package(Threads REQUIRED)

###############################
# Boost-backed interfaces
###############################
add_library(xs_thirdparty_boost_headers INTERFACE)
target_link_libraries(xs_thirdparty_boost_headers
    INTERFACE
        Boost::headers
        Boost::disable_autolinking
)
if (WIN32)
    target_compile_definitions(xs_thirdparty_boost_headers INTERFACE _WIN32_WINNT=0x0A00 WINVER=0x0A00)
    target_link_libraries(xs_thirdparty_boost_headers INTERFACE ws2_32 mswsock)
endif()
add_library(de::thirdparty::boost_headers ALIAS xs_thirdparty_boost_headers)

add_library(xs_thirdparty_boost_log INTERFACE)
target_link_libraries(xs_thirdparty_boost_log
    INTERFACE
        xs_thirdparty_boost_headers
        Boost::log_setup
        Boost::log
)
add_library(de::thirdparty::boost_log ALIAS xs_thirdparty_boost_log)
add_library(de::thirdparty::spdlog ALIAS xs_thirdparty_boost_log)

add_library(xs_thirdparty_boost_json INTERFACE)
target_link_libraries(xs_thirdparty_boost_json
    INTERFACE
        xs_thirdparty_boost_headers
        Boost::json
)
add_library(de::thirdparty::boost_json ALIAS xs_thirdparty_boost_json)
add_library(de::thirdparty::nlohmann_json ALIAS xs_thirdparty_boost_json)

add_library(xs_thirdparty_boost_asio INTERFACE)
if (WIN32)
    # In local Debug clusters, IOCP timer wakeups stalled across nodes while socket I/O continued.
    # The select reactor checks expired timers on every return from the socket wait.
    target_compile_definitions(xs_thirdparty_boost_asio INTERFACE $<$<CONFIG:Debug>:BOOST_ASIO_DISABLE_IOCP>)
endif()
target_link_libraries(xs_thirdparty_boost_asio
    INTERFACE
        xs_thirdparty_boost_headers
        Boost::system
        Threads::Threads
)
add_library(de::thirdparty::boost_asio ALIAS xs_thirdparty_boost_asio)
add_library(de::thirdparty::asio ALIAS xs_thirdparty_boost_asio)

###############################
# zeromq
###############################
set(BUILD_SHARED OFF CACHE BOOL "" FORCE)
set(BUILD_STATIC ON CACHE BOOL "" FORCE)
set(BUILD_TESTS OFF CACHE BOOL "" FORCE)
set(ZMQ_BUILD_TESTS OFF CACHE BOOL "" FORCE)
set(ENABLE_DRAFTS OFF CACHE BOOL "" FORCE)
set(ENABLE_WS OFF CACHE BOOL "" FORCE)
set(WITH_DOC OFF CACHE BOOL "" FORCE)
set(WITH_DOCS OFF CACHE BOOL "" FORCE)
set(WITH_PERF_TOOL OFF CACHE BOOL "" FORCE)
set(ENABLE_CPACK OFF CACHE BOOL "" FORCE)
set(ENABLE_CLANG OFF CACHE BOOL "" FORCE)
add_subdirectory(zeromq)

add_library(xs_thirdparty_zeromq INTERFACE)
target_link_libraries(xs_thirdparty_zeromq INTERFACE libzmq-static)
add_library(de::thirdparty::zeromq ALIAS xs_thirdparty_zeromq)

###############################
# azmq
###############################
set(XS_AZMQ_ROOT "${CMAKE_CURRENT_LIST_DIR}/AZMQ/azmq-1.0.3")
if (NOT EXISTS "${XS_AZMQ_ROOT}/azmq/socket.hpp")
    message(FATAL_ERROR "Vendored azmq headers were not found under ${XS_AZMQ_ROOT}.")
endif()

add_library(xs_thirdparty_azmq INTERFACE)
target_include_directories(xs_thirdparty_azmq INTERFACE "${XS_AZMQ_ROOT}")
target_link_libraries(xs_thirdparty_azmq
    INTERFACE
        xs_thirdparty_boost_asio
        xs_thirdparty_zeromq
)
add_library(de::thirdparty::azmq ALIAS xs_thirdparty_azmq)

###############################
# kcp
###############################
set(XS_KCP_ROOT "${CMAKE_CURRENT_LIST_DIR}/kcp")
if (NOT EXISTS "${XS_KCP_ROOT}/ikcp.h" OR NOT EXISTS "${XS_KCP_ROOT}/ikcp.c")
    message(FATAL_ERROR "Vendored KCP sources were not found under ${XS_KCP_ROOT}.")
endif()

add_library(xs_thirdparty_kcp STATIC
    "${XS_KCP_ROOT}/ikcp.c"
)
set_source_files_properties("${XS_KCP_ROOT}/ikcp.c" PROPERTIES LANGUAGE CXX)
target_include_directories(xs_thirdparty_kcp PUBLIC "${XS_KCP_ROOT}")
add_library(de::thirdparty::kcp ALIAS xs_thirdparty_kcp)

###############################
# dotnet_host
###############################
set(XS_DOTNET_HOST_ROOT "${CMAKE_CURRENT_LIST_DIR}/dotnet_host")
set(XS_DOTNET_HOST_INCLUDE_DIR "${XS_DOTNET_HOST_ROOT}/include")
if (NOT EXISTS "${XS_DOTNET_HOST_INCLUDE_DIR}/nethost.h")
    message(FATAL_ERROR "Vendored dotnet_host headers were not found under ${XS_DOTNET_HOST_INCLUDE_DIR}.")
endif()

if (WIN32)
    set(XS_DOTNET_HOST_LIBRARY "${XS_DOTNET_HOST_ROOT}/win-x64/nethost.lib")
elseif (UNIX AND NOT APPLE)
    set(XS_DOTNET_HOST_LIBRARY "${XS_DOTNET_HOST_ROOT}/linux-x64/libnethost.a")
else()
    message(FATAL_ERROR "Vendored dotnet_host artifacts are only prepared for Windows and Linux.")
endif()

if (NOT EXISTS "${XS_DOTNET_HOST_LIBRARY}")
    message(FATAL_ERROR "Vendored nethost link artifact was not found at ${XS_DOTNET_HOST_LIBRARY}.")
endif()

add_library(xs_thirdparty_nethost INTERFACE)
target_include_directories(xs_thirdparty_nethost INTERFACE "${XS_DOTNET_HOST_INCLUDE_DIR}")
target_link_libraries(xs_thirdparty_nethost INTERFACE "${XS_DOTNET_HOST_LIBRARY}")
if (UNIX AND NOT APPLE)
    target_link_libraries(xs_thirdparty_nethost INTERFACE dl)
endif()
add_library(de::thirdparty::nethost ALIAS xs_thirdparty_nethost)
