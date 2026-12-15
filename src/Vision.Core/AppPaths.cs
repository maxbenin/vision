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

    public static string UserData => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Vision");

    public static string UserBackgrounds => Path.Combine(UserData, "Backgrounds");

    public static string SettingsFile => Path.Combine(UserData, "settings.json");
}