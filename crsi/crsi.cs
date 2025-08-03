using System;
using System.Collections.Generic;
using cAlgo.API;
using cAlgo.API.Indicators;
using cAlgo.API.Internals;

namespace cAlgo.Indicators
{
    // 定义指标属性，使用CloudAttribute来显示通道
    [Indicator(IsOverlay = false, TimeZone = TimeZones.UTC, AccessRights = AccessRights.None)]
    [Cloud("HighBand", "LowBand", Opacity = 0.2, FirstColor = "LightBlue")]
    public class CyclicSmoothedRSI : Indicator
    {
        // --- Parameters (对应 Pine Script 的 input) ---
        [Parameter("Dominant Cycle Length", DefaultValue = 30, MinValue = 10)]
        public int DomCycle { get; set; }

        [Parameter("Vibration", DefaultValue = 10, MinValue = 1)]
        public int Vibration { get; set; }

        [Parameter("Leveling (%)", DefaultValue = 10.0, MinValue = 1, MaxValue = 49)]
        public double Leveling { get; set; }

        // --- Outputs (对应 Pine Script 的 plot) ---
        [Output("cRSI", LineColor = "Fuchsia", PlotType = PlotType.Line)]
        public IndicatorDataSeries CRSI { get; set; }

        [Output("HighBand", LineColor = "Aqua", PlotType = PlotType.Line)]
        public IndicatorDataSeries HighBand { get; set; }

        [Output("LowBand", LineColor = "Aqua", PlotType = PlotType.Line)]
        public IndicatorDataSeries LowBand { get; set; }

        // --- 内部变量 ---
        private IndicatorDataSeries _rsi;
        private IndicatorDataSeries _upMoves;
        private IndicatorDataSeries _downMoves;
        private WellesWilderSmoothing _wilderUp;
        private WellesWilderSmoothing _wilderDown;

        private double _torque;
        private int _phasingLag;
        private int _cycleLen;
        private int _cyclicMemory;
       

        // Initialize 方法在指标首次加载时运行一次
        protected override void Initialize()
        {
            // --- 计算派生参数 ---
            _cycleLen = DomCycle / 2;
            if (_cycleLen < 1) _cycleLen = 1; // 确保周期至少为1

            _cyclicMemory = DomCycle * 2;
            _torque = 2.0 / (Vibration + 1);
            // C# 中整数除法会自动取整，这与 Pine Script 的行为一致
            _phasingLag = (Vibration - 1) / 2;

            // --- 初始化内部数据系列和指标 ---
            _rsi = CreateDataSeries();
            _upMoves = CreateDataSeries();
            _downMoves = CreateDataSeries();

            // 初始化 Wilder's Smoothing 指标
            _wilderUp = Indicators.WellesWilderSmoothing(_upMoves, _cycleLen);
            _wilderDown = Indicators.WellesWilderSmoothing(_downMoves, _cycleLen);
        }

        // Calculate 方法在每个新的 Bar 上运行
        public override void Calculate(int index)
        {
            // --- 1. 计算标准 RSI ---
            // 计算价格变化
            // 确保有足够的历史数据来计算价格变化
            if (index < 1)
            {
                // 对于第一个 bar (index = 0)，无法计算价格变化。
                // 将RSI和cRSI设置为中性值50，通道设置为无效。
                _rsi[index] = 50;
                CRSI[index] = 50;
                HighBand[index] = double.NaN;
                LowBand[index] = double.NaN;
                return; // 结束对第一个bar的处理
            }

            double change = Bars.ClosePrices[index] - Bars.ClosePrices[index - 1];
            
            // 分离上涨和下跌
            _upMoves[index] = Math.Max(change, 0);
            _downMoves[index] = -Math.Min(change, 0);

            // 获取平滑后的上涨和下跌值
            double up = _wilderUp.Result[index];
            double down = _wilderDown.Result[index];

            // 计算 RSI 值
            if (down == 0)
            {
                _rsi[index] = 100;
            }
            else if (up == 0)
            {
                _rsi[index] = 0;
            }
            else
            {
                _rsi[index] = 100 - (100 / (1 + up / down));
            }

            // --- 2. 计算 cRSI (周期性平滑 RSI) ---
            // 确保有足够的回溯数据来计算
            if (index < _phasingLag)
            {
                // 在有足够数据之前，可以设置为 50 或原始 RSI
                CRSI[index] = _rsi[index];
            }
            else
            {
                double prevCrsi = CRSI[index - 1];
                // 这是核心的平滑公式
                CRSI[index] = _torque * (2 * _rsi[index] - _rsi[index - _phasingLag]) + (1 - _torque) * prevCrsi;
            }

            // --- 3. 计算动态通道 (Dynamic Bands) ---
            // 确保有足够的回溯数据来计算通道
            if (index < _cyclicMemory)
            {
                // 在有足够数据之前，不绘制通道
                HighBand[index] = double.NaN;
                LowBand[index] = double.NaN;
            }
            else
            {
                // 使用 List 高效计算百分位数
                var recentCrsiValues = new List<double>();
                for (int i = 0; i < _cyclicMemory; i++)
                {
                    recentCrsiValues.Add(CRSI[index - i]);
                }
    
                recentCrsiValues.Sort(); // 对数据进行排序

                // 计算百分位数对应的索引
                // (N-1) * p, where p is the percentile
                double lowerIndex = (_cyclicMemory - 1) * (Leveling / 100.0);
                double upperIndex = (_cyclicMemory - 1) * ((100.0 - Leveling) / 100.0);

                // 四舍五入到最近的整数索引
                int lowIdx = (int)Math.Round(lowerIndex);
                int highIdx = (int)Math.Round(upperIndex);
                
                // 确保索引在有效范围内
                lowIdx = Math.Max(0, Math.Min(lowIdx, recentCrsiValues.Count - 1));
                highIdx = Math.Max(0, Math.Min(highIdx, recentCrsiValues.Count - 1));

                // 将较低的值赋给上边界，较高的值赋给下边界
                LowBand[index] = recentCrsiValues[highIdx];
                HighBand[index] = recentCrsiValues[lowIdx];
            }

           
        }
    }
}