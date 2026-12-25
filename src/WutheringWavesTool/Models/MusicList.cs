using Haiyu.Plugin.Services;

namespace Haiyu.Models;

public class MusicList
{
    public static List<string> GetHL() => ["Flow【Haloweak】"];

    public static List<string> GetLNXT() =>
        [LanguageService.GetStringByText("愿戴荣光坠入天渊"), "Daisy Crown", LanguageService.GetStringByText("誓约之枷，应许之愿"), "Against"];
}
