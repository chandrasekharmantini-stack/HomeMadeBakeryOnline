namespace Bakery.Domain.Entities;

public sealed class ApplicationSetting
{
    private ApplicationSetting()
    {
    }

    public int Id { get; private set; }
    public string SettingKey { get; private set; } = string.Empty;
    public string SettingValue { get; private set; } = string.Empty;
    public bool IsActive { get; private set; }
    public DateTime CreatedDate { get; private set; }
    public DateTime UpdatedDate { get; private set; }

    public static ApplicationSetting Create(string key, string value, DateTime utcNow) =>
        new()
        {
            SettingKey = key,
            SettingValue = value,
            IsActive = true,
            CreatedDate = utcNow,
            UpdatedDate = utcNow
        };

    public void Update(string value, DateTime utcNow)
    {
        SettingValue = value;
        IsActive = true;
        UpdatedDate = utcNow;
    }
}
