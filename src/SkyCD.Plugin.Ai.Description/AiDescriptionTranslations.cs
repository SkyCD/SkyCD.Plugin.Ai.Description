using System;
using SkyCD.SDK.Capabilities;
using SkyCD.SDK.Localization;

namespace SkyCD.Plugin.Ai.Description;

public sealed class AiDescriptionTranslations : IPluginCapability
{
    public AiDescriptionTranslations(ITranslationRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        registry.RegisterCatalog(new EmbeddedTranslationCatalog(typeof(AiDescriptionTranslations).Assembly,
            "SkyCD.Plugin.Ai.Description.Translations."));
    }
}
