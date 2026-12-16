using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Vision.Core;

public static class AppPaths
{
    private static string Assets => Path.Combine(AppContext.BaseDirectory, "Assets");

    public static string MattingModel => Path.Combine(Assets, "Models", "rvm_mobilenetv3_fp32.onnx");

    public static string BuiltInBackgrounds => Path.Combine(Assets, "Backgrounds");

    // DoNotVerify: sem ela, o .NET devolve "" quando ~/.config ainda não existe (usuário novo no Linux),
    // e as configurações iriam parar numa pasta "Vision" relativa à pasta atual.
    public static string UserData => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify),
        "Vision");

    public static string UserBackgrounds => Path.Combine(UserData, "Backgrounds");

    public static string SettingsFile => Path.Combine(UserData, "settings.json");
}