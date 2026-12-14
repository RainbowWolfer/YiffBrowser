using RW.Base.WPF.Events;
using YiffBrowser.BaseFramework.Services;

namespace YiffBrowser.BaseFramework.Events;

public class ProfileDataImportedEvent : PubSubEvent<ProfileDataImportedEventArgs>;

public class ProfileDataImportedEventArgs(SettingsPackageSections importedSections) : EventArgs {
	public SettingsPackageSections ImportedSections { get; } = importedSections;
}
