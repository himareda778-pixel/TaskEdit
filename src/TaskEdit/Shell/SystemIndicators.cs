using System;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using TaskEdit.Diagnostics;

namespace TaskEdit.Shell
{
    internal sealed class IndicatorState
    {
        public bool NetworkKnown { get; set; }
        public bool NetworkAvailable { get; set; }
        public string NetworkSource { get; set; }

        public bool VolumeKnown { get; set; }
        public int VolumePercent { get; set; }
        public bool Muted { get; set; }
        public string VolumeSource { get; set; }

        public string Signature()
        {
            return (NetworkKnown ? (NetworkAvailable ? "n1" : "n0") : "n?") + "/" +
                   (VolumeKnown ? (Muted ? "m" : "v" + (VolumePercent / 5)) : "v?");
        }

        public string Describe()
        {
            return "network: " + (NetworkKnown ? (NetworkAvailable ? "connected" : "no connection") : "unavailable") +
                   " (" + NetworkSource + "); volume: " +
                   (VolumeKnown ? (Muted ? "muted" : VolumePercent + "%") : "unavailable") + " (" + VolumeSource + ")";
        }
    }

    /// <summary>
    /// The two live readings in the right capsule. Both come from a real call and both report "unavailable"
    /// rather than zero when the call cannot be made, so a missing reading never looks like a real one.
    /// </summary>
    internal static class SystemIndicators
    {
        [DllImport("winmm.dll")]
        private static extern int waveOutGetVolume(IntPtr hwo, out uint volume);

        private static string _lastLogged;

        public static IndicatorState Read()
        {
            var state = new IndicatorState();

            try
            {
                bool available = NetworkInterface.GetIsNetworkAvailable();
                bool anyUp = false;
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus == OperationalStatus.Up &&
                        ni.NetworkInterfaceType != NetworkInterfaceType.Loopback &&
                        ni.NetworkInterfaceType != NetworkInterfaceType.Tunnel)
                    {
                        anyUp = true;
                        break;
                    }
                }
                state.NetworkKnown = true;
                state.NetworkAvailable = available && anyUp;
                state.NetworkSource = "NetworkInterface.GetAllNetworkInterfaces";
            }
            catch (Exception ex)
            {
                state.NetworkKnown = false;
                state.NetworkSource = "unavailable: " + ex.GetType().Name;
            }

            try
            {
                uint raw;
                int result = waveOutGetVolume(IntPtr.Zero, out raw);
                if (result == 0)
                {
                    int left = (int)(raw & 0xFFFF);
                    int percent = (int)Math.Round(left / 655.35);
                    state.VolumeKnown = true;
                    state.VolumePercent = Math.Max(0, Math.Min(100, percent));
                    state.Muted = left == 0;
                    state.VolumeSource = "waveOutGetVolume";
                }
                else
                {
                    state.VolumeKnown = false;
                    state.VolumeSource = "waveOutGetVolume returned " + result;
                }
            }
            catch (Exception ex)
            {
                state.VolumeKnown = false;
                state.VolumeSource = "unavailable: " + ex.GetType().Name;
            }

            string signature = state.Signature();
            if (signature != _lastLogged)
            {
                _lastLogged = signature;
                Log.Info("indicators :: " + state.Describe());
            }
            return state;
        }
    }
}
