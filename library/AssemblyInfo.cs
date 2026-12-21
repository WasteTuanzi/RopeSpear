using System.Runtime.CompilerServices;

// 第一方绳矛适配需要延迟投掷、收回 checkpoint 和独立管道效果，
// 不把这些实现细节全部公开为第三方稳定 API。
[assembly: InternalsVisibleTo("RopeSpear")]
