using SecretHistories.Infrastructure.Modding;

// 入口类名必须等于「模组显示名去掉所有非字母数字字符」。
// 当前 mods\Woods\synopsis.json 的 name 是 "Woods"，因此类名必须是 Woods。
// 若以后再改模组名，必须同步改这里，否则游戏找不到入口（日志表现为
// "Tried to get a class type named X ... returning null"）。
// 方法必须是 static —— 游戏用 MethodInfo.Invoke(null, args) 调用。
public class Woods
{
    public static void Initialise(Mod mod)
    {
        JungleStudyCore.Bootstrap.Run(mod);
    }
}
