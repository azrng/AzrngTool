namespace AzrngTools.Models.Image;

/// <summary>
/// 单张图片的无损压缩处理状态。
/// </summary>
public enum ImageCompressStatus
{
    /// <summary>压缩成功且体积减小，已写出到输出目录。</summary>
    Compressed,

    /// <summary>无损重编码后体积未减小（等于或大于原图），保留原图未写出。</summary>
    NoGain,

    /// <summary>该格式无法在纯托管层做无损压缩（如 JPEG），已跳过。</summary>
    Skipped,

    /// <summary>读取或处理失败。</summary>
    Failed,
}
