using Mapster;
using RW.Base.WPF.DependencyInjections;
using RW.Base.WPF.Extensions;
using RW.Base.WPF.Interfaces;
using RW.Common.Helpers;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using YiffBrowser.E621.Interfaces;

namespace YiffBrowser;

/// <summary>
/// Only scan YiffBrowser assemblies and types that IoC / dock panels actually consume.
/// The previous skip-list still pulled in WinRT, compiler-generated types, and every view.
/// </summary>
internal sealed class AppDllLoader : DllLoader {
	private static readonly HashSet<string> AllowedAssemblyNames = new(StringComparer.OrdinalIgnoreCase) {
		"YiffBrowser",
		"YiffBrowser.BaseFramework",
		"YiffBrowser.E621",
	};

	private static readonly Type[] AllowedMarkers = [
		typeof(ISingletonDependency),
		typeof(ITransientDependency),
		typeof(IStartup),
		typeof(IRegister),
		typeof(IDockPanel),
	];

	protected override bool MatchAssembly(AssemblyFileInfo fileInfo) {
		string name = Path.GetFileNameWithoutExtension(fileInfo.FileName);
		return name.IsNotBlank() && AllowedAssemblyNames.Contains(name);
	}

	protected override bool MatchType(Type type) {
		if (!type.IsClass || type.IsAbstract || type.FullName.IsBlank()) {
			return false;
		}

		if (type.Name.StartsWith('<') || type.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false)) {
			return false;
		}

		string? ns = type.Namespace;
		if (ns is null || !ns.StartsWith("YiffBrowser", StringComparison.Ordinal)) {
			return false;
		}

		foreach (Type marker in AllowedMarkers) {
			if (marker.IsAssignableFrom(type)) {
				return true;
			}
		}

		return false;
	}

	protected override void AfterInitialized(IReadOnlyList<Assembly> assemblies, IReadOnlyList<Type> types) {
		base.AfterInitialized(assemblies, types);

#if DEBUG
		Debug.WriteLine($"DllLoader whitelist: {assemblies.Count} assemblies, {types.Count} types");
		foreach (Assembly assembly in assemblies.OrderBy(a => a.GetName().Name, StringComparer.Ordinal)) {
			Debug.WriteLine($"  Assembly: {assembly.GetName().Name}");
		}

		foreach (Type type in types.OrderBy(t => t.FullName, StringComparer.Ordinal)) {
			Debug.WriteLine($"  Type: {type.FullName}");
		}
#endif
	}
}
