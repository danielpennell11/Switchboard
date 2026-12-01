using System;
using System.Runtime.InteropServices;
using System.Text;

namespace Switchboard
{
    /// <summary>
    /// Sends LG's own input-switch command through the NVIDIA driver.
    ///
    /// Many LG monitors ignore the standard DDC/CI input command (VCP 0x60) and report their input
    /// wrongly. They do obey LG's alternate command: VCP 0xF4 sent from I2C source address 0x50.
    /// Windows' monitor API always uses source address 0x51, so it can't send it. NVIDIA's NvAPI
    /// can write the raw DDC/CI bytes, so we can. Needs an NVIDIA GPU; does nothing otherwise.
    /// </summary>
    internal static unsafe class NvDdc
    {
        [DllImport("nvapi64.dll", EntryPoint = "nvapi_QueryInterface", CallingConvention = CallingConvention.Cdecl)]
        static extern IntPtr QueryInterface(uint id);

        const uint IdInitialize = 0x0150E828;
        const uint IdGetDisplayIdByDisplayName = 0xAE457190;
        const uint IdGetGpuAndOutputIdFromDisplayId = 0x112BA1A5;
        const uint IdI2CWrite = 0xE812EB07;
        const uint IdI2CWriteEx = 0x283AC65A;

        [StructLayout(LayoutKind.Sequential)]
        struct I2CInfoV3
        {
            public uint Version;
            public uint DisplayMask;
            public byte IsDdcPort;
            public byte DeviceAddress;
            public IntPtr RegisterAddress;
            public uint RegisterAddressSize;
            public IntPtr Data;
            public uint Size;
            public uint SpeedDeprecated;   // must be 0xFFFF
            public uint SpeedKhz;          // 0 = default
            public byte PortId;
            public uint PortIdSet;
        }

        static readonly object Gate = new object();
        static bool? available;

        /// <summary>True when the NVIDIA driver is present and its API started.</summary>
        public static bool Available
        {
            get
            {
                lock (Gate)
                {
                    if (available is bool known) return known;
                    try
                    {
                        var init = QueryInterface(IdInitialize);
                        available = init != IntPtr.Zero && ((delegate* unmanaged[Cdecl]<int>)init)() == 0;
                    }
                    catch (Exception ex) when (ex is DllNotFoundException || ex is EntryPointNotFoundException || ex is BadImageFormatException)
                    {
                        available = false; // not an NVIDIA PC
                    }
                    catch (Exception ex)
                    {
                        available = false;
                        App.Log("NVIDIA DDC unavailable: " + ex.Message);
                    }
                    return available.Value;
                }
            }
        }

        /// <summary>LG's code for a standard (VCP 0x60) input code, or 0 if LG has none.</summary>
        public static byte LgCodeFor(int standardInput) => standardInput switch
        {
            0x11 => 0x90, // HDMI 1
            0x12 => 0x91, // HDMI 2
            0x13 => 0x92, // HDMI 3
            0x0F => 0xD0, // DisplayPort 1
            0x10 => 0xD1, // DisplayPort 2
            0x1B => 0xD1, // USB-C (shares LG's second DisplayPort code)
            _ => 0,
        };

        /// <summary>
        /// Switches the LG monitor shown as <paramref name="gdiDevice"/> (e.g. \\.\DISPLAY1)
        /// to a standard input code. Returns false if it couldn't be sent.
        /// </summary>
        public static bool SetLgInput(string gdiDevice, int standardInput)
        {
            byte lg = LgCodeFor(standardInput);
            if (lg == 0 || string.IsNullOrEmpty(gdiDevice) || !Available) return false;
            lock (Gate)
            {
                try
                {
                    if (!Output(gdiDevice, out IntPtr gpu, out uint outputId)) return false;
                    int r = Write(gpu, outputId, source: 0x50, vcp: 0xF4, value: lg);
                    if (r != 0) App.Log($"LG input switch on {gdiDevice} failed (NvAPI {r}).");
                    return r == 0;
                }
                catch (Exception ex)
                {
                    App.Log("LG input switch: " + ex.Message);
                    return false;
                }
            }
        }

        static bool Output(string gdiDevice, out IntPtr gpu, out uint outputId)
        {
            gpu = IntPtr.Zero;
            outputId = 0;
            var name = Encoding.ASCII.GetBytes(gdiDevice + "\0");
            uint displayId;
            fixed (byte* p = name)
            {
                if (((delegate* unmanaged[Cdecl]<byte*, uint*, int>)QueryInterface(IdGetDisplayIdByDisplayName))(p, &displayId) != 0) return false;
            }
            IntPtr g;
            uint o;
            if (((delegate* unmanaged[Cdecl]<uint, IntPtr*, uint*, int>)QueryInterface(IdGetGpuAndOutputIdFromDisplayId))(displayId, &g, &o) != 0) return false;
            gpu = g;
            outputId = o;
            return true;
        }

        /// <summary>Writes a DDC/CI "Set VCP Feature" message: dest 0x6E, source, 0x84, 0x03, code, high, low, checksum.</summary>
        static int Write(IntPtr gpu, uint outputId, byte source, byte vcp, byte value)
        {
            byte[] payload = { 0x84, 0x03, vcp, 0x00, value, 0 };
            byte checksum = (byte)(0x6E ^ source);
            for (int i = 0; i < 5; i++) checksum ^= payload[i];
            payload[5] = checksum;
            byte register = source;

            fixed (byte* data = payload)
            {
                var info = new I2CInfoV3
                {
                    DisplayMask = outputId,
                    IsDdcPort = 1,
                    DeviceAddress = 0x6E,
                    RegisterAddress = (IntPtr)(&register),
                    RegisterAddressSize = 1,
                    Data = (IntPtr)data,
                    Size = (uint)payload.Length,
                    SpeedDeprecated = 0xFFFF,
                };
                info.Version = (uint)sizeof(I2CInfoV3) | (3u << 16);

                int r = ((delegate* unmanaged[Cdecl]<IntPtr, I2CInfoV3*, int>)QueryInterface(IdI2CWrite))(gpu, &info);
                if (r != 0)
                {
                    uint unused = 0;
                    r = ((delegate* unmanaged[Cdecl]<IntPtr, I2CInfoV3*, uint*, int>)QueryInterface(IdI2CWriteEx))(gpu, &info, &unused);
                }
                return r;
            }
        }
    }
}
