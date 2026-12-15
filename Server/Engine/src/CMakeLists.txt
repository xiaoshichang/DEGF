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

# Embed the dashboard so the executable needs no separate web root or CDN.
set(dashboard_dir "${CMAKE_CURRENT_SOURCE_DIR}/server/gm")
set_property(DIRECTORY APPEND PROPERTY CMAKE_CONFIGURE_DEPENDS
    "${dashboard_dir}/PerformanceDashboard.html" "${dashboard_dir}/PerformanceDashboard.js"
    "${dashboard_dir}/PerformanceCharts.js")
file(READ "${dashboard_dir}/PerformanceCharts.js" charts_js)
file(READ "${dashboard_dir}/PerformanceDashboard.html" dashboard_html)
file(READ "${dashboard_dir}/PerformanceDashboard.js" dashboard_js)
configure_file("${dashboard_dir}/PerformanceDashboard.h.in" PerformanceDashboard.generated.h @ONLY)
target_include_directories(DEServer PRIVATE "${CMAKE_CURRENT_BINARY_DIR}")
if (MSVC)
    set_source_files_properties(server/gm/GMHttpHandler.cpp PROPERTIES COMPILE_OPTIONS "/utf-8")
endif()
