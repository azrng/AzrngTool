using Azrng.Core.Results;
using AzrngTools.Models.Image;

namespace AzrngTools.Services.Image;

/// <summary>
/// 图片无损压缩能力：对支持的格式做严格无损重编码，仅在体积减小时写出到源目录下的 compressed 子目录。
/// </summary>
public interface IImageCompressService
{
    /// <summary>
    /// 批量无损压缩图片：逐张处理，每张独立成功/失败，互不影响。
    /// PNG 走无损重编码（剥离冗余元数据，像素不变）；JPEG 等无法在纯托管层无损压缩的格式标记为跳过。
    /// </summary>
    /// <param name="filePaths">源图片绝对路径集合。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    Task<IResultModel<ImageCompressBatchResult>> CompressBatchAsync(
        IReadOnlyList<string> filePaths,
        CancellationToken cancellationToken = default);
}
