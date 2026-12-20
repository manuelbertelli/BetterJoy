using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Xunit;

namespace BetterJoy.Tests;

public class HidApiExportsTests
{
    // Every entry point imported by BetterJoy.HIDApi.Native.NativeMethods.
    // The fork hidapi (thirdparty/hidapi 0.16) adds hid_read_interrupt /
    // hid_read_clear_interrupt; an older/prebuilt DLL lacks them and fails at
    // runtime with EntryPointNotFoundException (e.g. on Home-held shutdown).
    private static readonly string[] RequiredExports =
    {
        "hid_init", "hid_exit", "hid_enumerate", "hid_free_enumeration",
        "hid_open", "hid_open_path", "hid_write", "hid_read_timeout", "hid_read",
        "hid_read_interrupt", "hid_read_clear_interrupt", "hid_set_nonblocking",
        "hid_send_feature_report", "hid_get_feature_report", "hid_close",
        "hid_get_manufacturer_string", "hid_get_product_string",
        "hid_get_serial_number_string", "hid_get_indexed_string",
        "hid_error", "hid_error_code", "hid_winapi_get_container_id",
        "hid_winapi_get_instance_string", "hid_winapi_get_parent_instance_string",
        "hid_hotplug_register_callback", "hid_hotplug_deregister_callback",
    };

    [Fact]
    public void HidApiDll_ExportsEveryImportedEntryPoint()
    {
        var arch = RuntimeInformation.ProcessArchitecture == Architecture.X86 ? "x86" : "x64";
        var path = Path.Combine(AppContext.BaseDirectory, arch, "hidapi.dll");
        Assert.True(File.Exists(path), $"hidapi.dll not found at {path}");

        Assert.True(NativeLibrary.TryLoad(path, out var handle), $"could not load {path}");
        try
        {
            var missing = new List<string>();
            foreach (var name in RequiredExports)
            {
                if (!NativeLibrary.TryGetExport(handle, name, out _))
                {
                    missing.Add(name);
                }
            }

            Assert.True(missing.Count == 0,
                $"{path} is missing exports: {string.Join(", ", missing)}");
        }
        finally
        {
            NativeLibrary.Free(handle);
        }
    }
}
