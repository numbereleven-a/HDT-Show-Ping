using System;
using System.IO;
using Hearthstone_Deck_Tracker;
using Hearthstone_Deck_Tracker.Utility.Logging;

namespace ShowPing
{
    public class ShowPingSettings
    {
        internal const int CurrentSchemaVersion = 2;

        public int SettingsSchemaVersion { get; set; }
        public bool ShowServerPing { get; set; } = true;
        public bool ShowPacketLoss { get; set; } = true;
        public bool OnlyShowFailedChecksWhenDetected { get; set; } = true;
        public bool ShowEndpointIp { get; set; }
        public bool ShowRegion { get; set; } = true;
        internal bool NeedsProbe => ShowServerPing || ShowPacketLoss;
        internal bool HasDisplayData => NeedsProbe || ShowEndpointIp || ShowRegion;
        public bool CompactMode { get; set; } = true;
        public bool PinNetworkOverlayPosition { get; set; } = true;
        public bool NetworkOverlayManualPosition { get; set; }
        public int FontWeightMode { get; set; } = 1;
        public int TextScalePercent { get; set; } = 100;
        public int OverlayOpacityPercent { get; set; } = 10;
        public int CheckIntervalSeconds { get; set; } = 3;
        public double NetworkOverlayLeft { get; set; } = 100;
        public double NetworkOverlayTop { get; set; } = 100;
        public double PositionCanvasWidth { get; set; }
        public double PositionCanvasHeight { get; set; }
        public double NetworkOverlayWidth { get; set; } = 106;
        public double NetworkOverlayHeight { get; set; } = 36;

        public ShowPingSettings Clone()
        {
            return new ShowPingSettings
            {
                SettingsSchemaVersion = SettingsSchemaVersion,
                ShowServerPing = ShowServerPing,
                ShowPacketLoss = ShowPacketLoss,
                OnlyShowFailedChecksWhenDetected = OnlyShowFailedChecksWhenDetected,
                ShowEndpointIp = ShowEndpointIp,
                ShowRegion = ShowRegion,
                CompactMode = CompactMode,
                PinNetworkOverlayPosition = PinNetworkOverlayPosition,
                NetworkOverlayManualPosition = NetworkOverlayManualPosition,
                FontWeightMode = FontWeightMode,
                TextScalePercent = TextScalePercent,
                OverlayOpacityPercent = OverlayOpacityPercent,
                CheckIntervalSeconds = CheckIntervalSeconds,
                NetworkOverlayLeft = NetworkOverlayLeft,
                NetworkOverlayTop = NetworkOverlayTop,
                PositionCanvasWidth = PositionCanvasWidth,
                PositionCanvasHeight = PositionCanvasHeight,
                NetworkOverlayWidth = NetworkOverlayWidth,
                NetworkOverlayHeight = NetworkOverlayHeight
            };
        }

        public void Normalize()
        {
            if (CheckIntervalSeconds < 2)
                CheckIntervalSeconds = 2;
            if (CheckIntervalSeconds > 10)
                CheckIntervalSeconds = 10;
            if (TextScalePercent < 75)
                TextScalePercent = 75;
            if (TextScalePercent > 150)
                TextScalePercent = 150;
            if (OverlayOpacityPercent < 10)
                OverlayOpacityPercent = 10;
            if (OverlayOpacityPercent > 100)
                OverlayOpacityPercent = 100;
            if (FontWeightMode < 0)
                FontWeightMode = 0;
            if (FontWeightMode > 3)
                FontWeightMode = 3;
            if (double.IsNaN(NetworkOverlayWidth) || double.IsInfinity(NetworkOverlayWidth))
                NetworkOverlayWidth = 106;
            if (double.IsNaN(NetworkOverlayHeight) || double.IsInfinity(NetworkOverlayHeight))
                NetworkOverlayHeight = 36;
            NetworkOverlayWidth = Math.Max(70, Math.Min(4000, NetworkOverlayWidth));
            NetworkOverlayHeight = Math.Max(18, Math.Min(4000, NetworkOverlayHeight));
            if (double.IsNaN(NetworkOverlayLeft) || double.IsInfinity(NetworkOverlayLeft))
                NetworkOverlayLeft = 100;
            if (double.IsNaN(NetworkOverlayTop) || double.IsInfinity(NetworkOverlayTop))
                NetworkOverlayTop = 100;
            if (NetworkOverlayLeft < 0)
                NetworkOverlayLeft = 0;
            if (NetworkOverlayTop < 0)
                NetworkOverlayTop = 0;
            if (!(PositionCanvasWidth > 0 && PositionCanvasWidth < double.PositiveInfinity
                && PositionCanvasHeight > 0 && PositionCanvasHeight < double.PositiveInfinity))
                PositionCanvasWidth = PositionCanvasHeight = 0;
        }
    }

    internal static class SettingsStore
    {
        private static readonly string FilePath = Path.Combine(Config.AppDataPath, "showping.xml");

        public static ShowPingSettings Load()
        {
            if (!File.Exists(FilePath))
                return CreateDefaultSettings();

            try
            {
                var settings = XmlManager<ShowPingSettings>.Load(FilePath);
                var migrated = MigrateSettings(settings);
                settings.Normalize();
                if (migrated)
                    Save(settings);
                return settings;
            }
            catch (Exception ex)
            {
                Log.Error("ShowPing settings load error:\n" + ex);
                return CreateDefaultSettings();
            }
        }

        public static void Save(ShowPingSettings settings)
        {
            try
            {
                settings.SettingsSchemaVersion = ShowPingSettings.CurrentSchemaVersion;
                settings.Normalize();
                XmlManager<ShowPingSettings>.Save(FilePath, settings);
            }
            catch (Exception ex)
            {
                Log.Error("ShowPing settings save error:\n" + ex);
            }
        }

        private static ShowPingSettings CreateDefaultSettings()
        {
            return new ShowPingSettings
            {
                SettingsSchemaVersion = ShowPingSettings.CurrentSchemaVersion
            };
        }

        internal static bool MigrateSettings(ShowPingSettings settings)
        {
            if (settings.SettingsSchemaVersion >= ShowPingSettings.CurrentSchemaVersion)
                return false;

            settings.PinNetworkOverlayPosition = true;
            settings.SettingsSchemaVersion = ShowPingSettings.CurrentSchemaVersion;
            return true;
        }
    }
}
