using Azrng.Core.Results;

namespace AzrngTools.Services.Image;

/// <summary>
/// 图片压缩模块统一结果包装，集中失败码，沿用各业务域各自的错误码前缀。
/// </summary>
internal static class ImageResultModel
{
    private const string FailureCode = "IMAGE_ERROR";

    public static IResultModel<T> Success<T>(T data, string message)
    {
        return ResultModelFactory.Success(data, message);
    }

    public static IResultModel<T> Failure<T>(string message)
    {
        return ResultModelFactory.Failure<T>(message, FailureCode);
    }
}
