namespace Waves.Core.Models.CoreApi
{
    public class KuroGameApiConfig:IGameAPIConfig
    {
        private const string WavesPackageStatePath = "Client/Saved/LauncherBridge/PackageState.json";

        /// <summary>分包协议专用地址，与旧服 ConfigUrl 分离。</summary>
        public string? BunleConfigUrl { get; set; }
        public string? PackageStatePath { get; set; }
        public string? BunleBackUpConfigUrl { get; set; }
        public string? BunleDefaultBundleName { get; set; }
        public string? BunleAppKey { get; set; }
        public string? BunleServerCode { get; set; }
        public string? BunleLauncherAppId { get; set; }
        public string? BunleLauncherAppKey { get; set; }
        public string? BunleLauncherConfigUrl { get; set; }
        public string? BunleLauncherBackUpConfigUrl { get; set; }
        /// <summary>
        /// 版本
        /// </summary>
        public string BunleVersion { get; set;  }

        public static string[] BaseAddress =
        [
            "https://prod-cn-alicdn-gamestarter.kurogame.com",
            "https://prod-alicdn-gamestarter.kurogame.com",
            "https://prod-volcdn-gamestarter.kurogame.com",
            "https://prod-tencentcdn-gamestarter.kurogame.com",
        ];

        #region BaseData

        public string GameID { get; set; }

        public string? PKGId { get; set;  }
        public string AppId { get; set; }

        public string AppKey { get; set; }

        public string AppKeyV2 { get; set;  }

        public string GameIdentity { get; set; }

        public string GameExeName { get; set; }

        public string ConfigUrl { get; set; }

        public string LauncherConfigUrl { get; set; }

        public string Language { get; set; }
        #endregion

        public static KuroGameApiConfig MainAPiConfig =>
            new KuroGameApiConfig()
            {
                AppId = "10003",
                PackageStatePath = WavesPackageStatePath,
                GameID = "G152",
                AppKey = "Y8xXrXk65DqFHEDgApn3cpK5lfczpFx5",
                AppKeyV2 = "oLNgHF1CESo51DGHN2odtp40e3oI1HfZ",
                BunleConfigUrl = "https://prod-cn-alicdn-gamestarter.kurogame.com/launcher/game/10003_oLNgHF1CESo51DGHN2odtp40e3oI1HfZ/G152/official/index.json",
                BunleBackUpConfigUrl = "https://prod-volcdn-gamestarter.kurogame.xyz/launcher/game/10003_oLNgHF1CESo51DGHN2odtp40e3oI1HfZ/G152/official/index.json",
                BunleDefaultBundleName = "HD",
                BunleAppKey = "oLNgHF1CESo51DGHN2odtp40e3oI1HfZ",
                BunleServerCode = "official",
                BunleLauncherAppId = "10003",
                BunleLauncherAppKey = "oLNgHF1CESo51DGHN2odtp40e3oI1HfZ",
                BunleLauncherConfigUrl = "https://prod-cn-alicdn-gamestarter.kurogame.com/launcher/app/10003_oLNgHF1CESo51DGHN2odtp40e3oI1HfZ/index.json",
                BunleLauncherBackUpConfigUrl = "https://prod-volcdn-gamestarter.kurogame.xyz/launcher/app/10003_oLNgHF1CESo51DGHN2odtp40e3oI1HfZ/index.json",
                GameIdentity = "Aki",
                GameExeName = "Wuthering Waves.exe",
                ConfigUrl =
                    "https://prod-volcdn-gamestarter.kurogame.xyz/launcher/game/G152/10003_Y8xXrXk65DqFHEDgApn3cpK5lfczpFx5/index.json",
                LauncherConfigUrl =
                    "https://prod-cn-alicdn-gamestarter.kurogame.com/launcher/launcher/10003_Y8xXrXk65DqFHEDgApn3cpK5lfczpFx5/G152/index.json",
                Language = "zh-Hans",
                PKGId = "A1381"
            };

        public static KuroGameApiConfig GlobalConfig =>
            new KuroGameApiConfig()
            {
                AppId = "50004",
                PackageStatePath = WavesPackageStatePath,
                GameID = "G153",
                AppKey = "obOHXFrFanqsaIEOmuKroCcbZkQRBC7c",
                BunleConfigUrl = "https://prod-alicdn-gamestarter.kurogame.com/launcher/game/50004_P7xcUZnEr1AXIGON25E6KjpOgTlVrg6e/G153/official/index.json",
                BunleBackUpConfigUrl = "https://prod-volcdn-gamestarter.kurogame.net/launcher/game/50004_P7xcUZnEr1AXIGON25E6KjpOgTlVrg6e/G153/official/index.json",
                BunleDefaultBundleName = "HD",
                BunleAppKey = "P7xcUZnEr1AXIGON25E6KjpOgTlVrg6e",
                BunleServerCode = "official",
                BunleLauncherAppId = "50004",
                BunleLauncherAppKey = "P7xcUZnEr1AXIGON25E6KjpOgTlVrg6e",
                BunleLauncherConfigUrl = "https://prod-alicdn-gamestarter.kurogame.com/launcher/app/50004_P7xcUZnEr1AXIGON25E6KjpOgTlVrg6e/index.json",
                BunleLauncherBackUpConfigUrl = "https://prod-volcdn-gamestarter.kurogame.net/launcher/app/50004_P7xcUZnEr1AXIGON25E6KjpOgTlVrg6e/index.json",
                GameIdentity = "Aki",
                PKGId = "A1730",
                GameExeName = "Wuthering Waves.exe",
                ConfigUrl =
                    "https://prod-alicdn-gamestarter.kurogame.com/launcher/game/G153/50004_obOHXFrFanqsaIEOmuKroCcbZkQRBC7c/index.json",
                LauncherConfigUrl =
                    "https://prod-alicdn-gamestarter.kurogame.com/launcher/launcher/50004_obOHXFrFanqsaIEOmuKroCcbZkQRBC7c/G153/index.json",
                Language = "zh-Hant",
            };

        public static KuroGameApiConfig BilibiliConfig =>
            new KuroGameApiConfig()
            {
                AppId = "10004",
                PackageStatePath = WavesPackageStatePath,
                GameID = "G152",
                AppKey = "j5GWFuUFlb8N31Wi2uS3ZAVHcb7ZGN7y",
                BunleConfigUrl = "https://prod-cn-alicdn-gamestarter.kurogame.com/launcher/game/10004_IY6xmlAusbImBjWrpPj1OwNuirXEO44x/G152/bilibili/index.json",
                BunleBackUpConfigUrl = "https://prod-volcdn-gamestarter.kurogame.xyz/launcher/game/10004_IY6xmlAusbImBjWrpPj1OwNuirXEO44x/G152/bilibili/index.json",
                BunleDefaultBundleName = "HD",
                BunleAppKey = "IY6xmlAusbImBjWrpPj1OwNuirXEO44x",
                BunleServerCode = "bilibili",
                BunleLauncherAppId = "10004",
                BunleLauncherAppKey = "IY6xmlAusbImBjWrpPj1OwNuirXEO44x",
                BunleLauncherConfigUrl = "https://prod-cn-alicdn-gamestarter.kurogame.com/launcher/app/10004_IY6xmlAusbImBjWrpPj1OwNuirXEO44x/index.json",
                BunleLauncherBackUpConfigUrl = "https://prod-volcdn-gamestarter.kurogame.xyz/launcher/app/10004_IY6xmlAusbImBjWrpPj1OwNuirXEO44x/index.json",
                GameIdentity = "Aki",
                PKGId = "A1421",
                GameExeName = "Wuthering Waves.exe",
                ConfigUrl =
                    "https://prod-cn-alicdn-gamestarter.kurogame.com/launcher/game/G152/10004_j5GWFuUFlb8N31Wi2uS3ZAVHcb7ZGN7y/index.json",
                LauncherConfigUrl =
                    "https://prod-cn-alicdn-gamestarter.kurogame.com/launcher/launcher/10004_j5GWFuUFlb8N31Wi2uS3ZAVHcb7ZGN7y/G152/index.json",
                Language = "zh-Hans",
            };

        #region 战双

        /// <summary>
        /// 战双官服
        /// </summary>
        public static KuroGameApiConfig MainBGRConfig =>
            WithPunishBundle(
                new KuroGameApiConfig()
                {
                    AppId = "10012",
                    GameID = "G148",
                    AppKey = "RnIUKs3r59Csliu3N0rl5uRWWBOFDaJL",
                    GameIdentity = "Haru",
                    GameExeName = "PGR.exe",
                    PKGId= "A1393",
                    ConfigUrl =
                        "https://prod-cn-alicdn-gamestarter.kurogame.com/launcher/game/G148/10012_RnIUKs3r59Csliu3N0rl5uRWWBOFDaJL/index.json",
                    LauncherConfigUrl =
                        "https://prod-volcdn-gamestarter.kurogame.xyz/launcher/launcher/10012_RnIUKs3r59Csliu3N0rl5uRWWBOFDaJL/G148/index.json",
                    Language = "zh-Hans",
                },
                "10003",
                "oLNgHF1CESo51DGHN2odtp40e3oI1HfZ",
                "official",
                "prod-cn-alicdn-gamestarter.kurogame.com",
                "prod-volcdn-gamestarter.kurogame.xyz"
            );

        /// <summary>
        /// 战双B服
        /// </summary>
        public static KuroGameApiConfig BiliBiliBGRConfig =>
            WithPunishBundle(
                new KuroGameApiConfig()
                {
                    AppId = "10011",
                    GameID = "G148",
                    AppKey = "qYQv6TyyyhCKD3ox3gssyolNPwMoCPZt",
                    GameIdentity = "Haru",
                    GameExeName = "PGR.exe",
                    PKGId= "A1508",
                    ConfigUrl =
                        "https://prod-cn-alicdn-gamestarter.kurogame.com/launcher/game/G148/10011_qYQv6TyyyhCKD3ox3gssyolNPwMoCPZt/index.json",
                    LauncherConfigUrl =
                        "https://prod-cn-alicdn-gamestarter.kurogame.com/launcher/launcher/10011_qYQv6TyyyhCKD3ox3gssyolNPwMoCPZt/G148/index.json",
                    Language = "zh-Hans",
                },
                "10011",
                "q7Lm2Xv9Pz4RaK8tNy5BcH3WsF6EjD0G",
                "bilibili",
                "prod-cn-alicdn-gamestarter.kurogame.com",
                "prod-volcdn-gamestarter.kurogame.xyz"
            );

        /// <summary>
        /// 战双国际服
        /// </summary>
        public static KuroGameApiConfig GlobalBGRConfig =>
            WithPunishBundle(
                new KuroGameApiConfig()
                {
                    AppId = "50015",
                    GameID = "G143",
                    AppKey = "LWdk9D2Ep9mpJmqBZZkcPBU2YNraEWBQ",
                    GameIdentity = "Haru",
                    GameExeName = "PGR.exe",
                    PKGId= "A1728",
                    ConfigUrl =
                        "https://prod-alicdn-gamestarter.kurogame.com/launcher/game/G143/50015_LWdk9D2Ep9mpJmqBZZkcPBU2YNraEWBQ/index.json",
                    LauncherConfigUrl =
                        "https://prod-alicdn-gamestarter.kurogame.com/launcher/launcher/50015_LWdk9D2Ep9mpJmqBZZkcPBU2YNraEWBQ/G143/index.json",
                    Language = "en",
                },
                "50004",
                "P7xcUZnEr1AXIGON25E6KjpOgTlVrg6e",
                "en",
                "prod-alicdn-gamestarter.kurogame.com",
                "prod-volcdn-gamestarter.kurogame.net"
            );

        /// <summary>
        /// 战双台服
        /// </summary>
        public static KuroGameApiConfig TWBGRConfig
            => WithPunishBundle(
                new KuroGameApiConfig()
                {
                    AppId = "50016",
                    GameID = "G279",
                    AppKey = "i2n5NLmdCAmOGP3J1tJOlWKNSMQuyWL7",
                    GameIdentity = "Haru",
                    GameExeName = "PGR.exe",
                    PKGId= "A1760",
                    ConfigUrl =
                        "https://prod-alicdn-gamestarter.kurogame.com/launcher/game/G279/50016_i2n5NLmdCAmOGP3J1tJOlWKNSMQuyWL7/index.json",
                    LauncherConfigUrl =
                        "https://prod-alicdn-gamestarter.kurogame.com/launcher/launcher/50016_i2n5NLmdCAmOGP3J1tJOlWKNSMQuyWL7/G279/index.json",
                    Language = "zh-Hant",
                },
                "50004",
                "P7xcUZnEr1AXIGON25E6KjpOgTlVrg6e",
                "tw",
                "prod-alicdn-gamestarter.kurogame.com",
                "prod-volcdn-gamestarter.kurogame.net"
            );

        #endregion


        private static KuroGameApiConfig WithPunishBundle(
            KuroGameApiConfig config,
            string launcherAppId,
            string appKey,
            string serverCode,
            string primaryHost,
            string backupHost
        )
        {
            var app = $"{launcherAppId}_{appKey}";
            var manifest = $"/launcher/game/{app}/{config.GameID}/{serverCode}/index.json";
            var launcher = $"/launcher/app/{app}/index.json";
            config.BunleAppKey = appKey;
            config.BunleServerCode = serverCode;
            config.BunleDefaultBundleName = "default";
            config.BunleConfigUrl = $"https://{primaryHost}{manifest}";
            config.BunleBackUpConfigUrl = $"https://{backupHost}{manifest}";
            config.BunleLauncherAppId = launcherAppId;
            config.BunleLauncherAppKey = appKey;
            config.BunleLauncherConfigUrl = $"https://{primaryHost}{launcher}";
            config.BunleLauncherBackUpConfigUrl = $"https://{backupHost}{launcher}";
            return config;
        }

        public CoreType ApiType => CoreType.Kuro;
    }

}
