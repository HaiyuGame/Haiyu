using Haiyu.Plugin.Services;

namespace Haiyu.Converter;

public partial class CardPoolTypeConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language)
    {
        if (value != null && value is CardPoolType type)
        {
            switch (type)
            {
                case CardPoolType.RoleActivity:
                    return LanguageService.GetStringByText("角色活动换取");
                case CardPoolType.WeaponsActivity:
                    return LanguageService.GetStringByText("武器活动换取");
                case CardPoolType.RoleResident:
                    return LanguageService.GetStringByText("角色常驻换取");
                case CardPoolType.WeaponsResident:
                    return LanguageService.GetStringByText("武器常驻换取");
                case CardPoolType.Beginner:
                    return LanguageService.GetStringByText("新手换取");
                case CardPoolType.BeginnerChoice:
                    return LanguageService.GetStringByText("新手自选");
                case CardPoolType.GratitudeOrientation:
                    return LanguageService.GetStringByText("感恩定向");
                default:
                    return Waves.Api.Models.Record.GameRecordNavigationItem.Default
                        .FirstOrDefault(p => p.Id == (int)type)?.DisplayName ?? $"未知池 #{(int)type}";
            }
        }
        return "";
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language)
    {
        throw new NotImplementedException();
    }
}
