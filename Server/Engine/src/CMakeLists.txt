file(GLOB_RECURSE DE_SERVER_SOURCE_FILES CONFIGURE_DEPENDS
    "${CMAKE_CURRENT_SOURCE_DIR}/*.cpp"
    "${CMAKE_CURRENT_SOURCE_DIR}/*.h"
)

add_executable(DEServer
    ${DE_SERVER_SOURCE_FILES}
)

target_link_libraries(DEServer
    PUBLIC
        de::thirdparty::azmq
        de::thirdparty::boost_asio
        de::thirdparty::boost_json
        de::thirdparty::boost_log
        de::thirdparty::kcp
        de::thirdparty::nethost
        de::thirdparty::zeromq
)

if (WIN32)
    target_link_libraries(DEServer PUBLIC Psapi Bcrypt)
endif()

target_compile_features(DEServer PUBLIC cxx_std_17)
target_include_directories(DEServer
    PUBLIC
        "${CMAKE_CURRENT_SOURCE_DIR}"
)
target_include_directories(DEServer
    PUBLIC
        "${PROJECT_SOURCE_DIR}/3rd"
)

if (WIN32)
    add_custom_command(
        TARGET DEServer
        POST_BUILD
        COMMAND ${CMAKE_COMMAND} -E copy_if_different
            "${PROJECT_SOURCE_DIR}/3rd/dotnet_host/win-x64/nethost.dll"
            "$<TARGET_FILE_DIR:DEServer>/nethost.dll"
    )
endif()
