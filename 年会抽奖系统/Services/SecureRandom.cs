using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

namespace AnnualLottery.Services
{
    /// <summary>
    /// 加密安全随机数封装：最终抽奖唯一随机源，严禁使用 System.Random
    /// </summary>
    public static class SecureRandom
    {
        /// <summary>返回 [0, exclusiveMax) 之间的均匀随机整数</summary>
        public static int NextInt(int exclusiveMax)
        {
            if (exclusiveMax <= 0) throw new ArgumentOutOfRangeException(nameof(exclusiveMax));
            return RandomNumberGenerator.GetInt32(exclusiveMax);
        }

        /// <summary>返回 [minInclusive, maxExclusive) 之间的均匀随机整数</summary>
        public static int NextInt(int minInclusive, int maxExclusive)
        {
            return RandomNumberGenerator.GetInt32(minInclusive, maxExclusive);
        }

        /// <summary>生成指定长度的纯数字字符串（工号），每位均由加密安全随机数产生</summary>
        public static string NextDigits(int length)
        {
            if (length < 1 || length > 16) throw new ArgumentOutOfRangeException(nameof(length));
            var sb = new StringBuilder(length);
            for (int i = 0; i < length; i++)
                sb.Append((char)('0' + RandomNumberGenerator.GetInt32(10)));
            return sb.ToString();
        }

        /// <summary>从列表中加密安全随机选一个</summary>
        public static T Pick<T>(IReadOnlyList<T> items)
        {
            if (items == null || items.Count == 0) throw new InvalidOperationException("候选池为空");
            return items[RandomNumberGenerator.GetInt32(items.Count)];
        }

        /// <summary>无放回地随机抽取 count 个不重复元素（加密安全 Fisher-Yates 洗牌）</summary>
        public static List<T> PickDistinct<T>(IReadOnlyList<T> pool, int count)
        {
            if (pool == null || count < 0 || count > pool.Count)
                throw new ArgumentException("抽取数量超出候选池范围");
            var copy = new List<T>(pool);
            for (int i = 0; i < count; i++)
            {
                int j = i + RandomNumberGenerator.GetInt32(copy.Count - i);
                T tmp = copy[i];
                copy[i] = copy[j];
                copy[j] = tmp;
            }
            return copy.GetRange(0, count);
        }
    }
}
