using QQCPA.Helpers;

namespace QQCPA.Controls;

/// <summary>文件夹气泡展开后的清单行。</summary>
public class ChatFileItemVm
{
    public string RelativePath { get; set; } = "";
    public long Size { get; set; }
    // 注意：此处必须写全限定名。属性名 SizeText 把同名的 QQCPA.Helpers.SizeText 类遮蔽掉了
    // （属性类型 string 与类类型不同，C# 的 "Color Color" 同名规则不适用），
    // 写成 SizeText.Format(Size) 会被绑定到 string.Format，编译报 CS1503。
    public string SizeText => QQCPA.Helpers.SizeText.Format(Size);
}
