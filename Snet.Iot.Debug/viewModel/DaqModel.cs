using CommunityToolkit.Mvvm.Input;
using ScottPlot.WPF;
using Snet.AllenBradley;
using Snet.Beckhoff;
using Snet.Cimon;
using Snet.Core.handler;
using Snet.DB;
using Snet.Delta;
using Snet.Driver.Core.Net;
using Snet.Fatek;
using Snet.Freedom;
using Snet.Fuji;
using Snet.GE;
using Snet.Inovance;
using Snet.Invt;
using Snet.Iot.Debug.chart;
using Snet.Keyence;
using Snet.Kossi;
using Snet.LSis;
using Snet.MegMeet;
using Snet.Mitsubishi;
using Snet.Modbus;
using Snet.Model.data;
using Snet.Model.@enum;
using Snet.Model.@interface;
using Snet.Omron;
using Snet.Opc.da.client;
using Snet.Opc.da.http.client;
using Snet.Opc.ua.client;
using Snet.OrientalMotor;
using Snet.Panasonic;
using Snet.PerformanceTesting;
using Snet.PQDIF;
using Snet.RKC;
using Snet.Siemens;
using Snet.Sim;
using Snet.TEP.master;
using Snet.Toyota;
using Snet.Turck;
using Snet.Utility;
using Snet.Vigor;
using Snet.WeCon;
using Snet.Windows.Controls.data;
using Snet.Windows.Controls.handler;
using Snet.Windows.Core.handler;
using Snet.Windows.Core.mvvm;
using Snet.XinJE;
using Snet.Yamatake;
using Snet.Yaskawa;
using Snet.Yokogawa;
using Snet.YuDian;
using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Windows;

namespace Snet.Iot.Debug.viewModel
{
    public sealed class DaqModel : BindNotify, IDisposable, IAsyncDisposable
    {
        #region 属性

        /// <summary>
        /// 图表操作
        /// </summary>
        private ChartOperate chartOperate = null!;

        /// <summary>
        /// 当前页独享的采集对象，首次执行有效命令时才使用面板配置创建
        /// </summary>
        private IDaq? daq;
        private Func<IDaq>? createDriver;
        // 记录实际挂接的驱动，重连或切换日志对象时先解除旧事件。
        private Driver.LogNet.ILogNet? driverLog;

        /// <summary>
        /// 标识符
        /// </summary>
        private string tag = string.Empty;

        private int disposed;

        /// <summary>
        /// ui信息处理器
        /// </summary>
        private readonly UiMessageHandler uiMessage_InfoEvent = new($"InfoEvent·{Guid.NewGuid()}");
        private readonly UiMessageHandler uiMessage_DataEvent = new($"DataEvent·{Guid.NewGuid()}");
        private readonly UiMessageHandler uiMessage_InteractionEvent = new($"InteractionEvent·{Guid.NewGuid()}");

        /// <summary>
        /// 选中的下标
        /// </summary>
        public int TabSelectedIndex
        {
            get => GetProperty(() => TabSelectedIndex);
            set => SetProperty(() => TabSelectedIndex, value);
        }

        /// <summary>
        /// 是否闪烁
        /// </summary>
        public bool DeviceStatusFlashing
        {
            get => GetProperty(() => DeviceStatusFlashing);
            set => SetProperty(() => DeviceStatusFlashing, value);
        }

        /// <summary>
        /// 设备状态常亮 绿色代表正常
        /// </summary>
        public bool DeviceStatusChangLiang
        {
            get => GetProperty(() => DeviceStatusChangLiang);
            set => SetProperty(() => DeviceStatusChangLiang, value);
        }

        /// <summary>
        /// LED 颜色
        /// </summary>
        public System.Windows.Media.Color LedColor
        {
            get => ledColor;
            set => SetProperty(ref ledColor, value);
        }
        private System.Windows.Media.Color ledColor = System.Windows.Media.Colors.Green;

        /// <summary>
        /// 数据类型
        /// </summary>
        public int DataType
        {
            get => dataType;
            set => SetProperty(ref dataType, value);
        }
        private int dataType = 21;

        /// <summary>
        /// 控件
        /// </summary>
        public WpfPlot ChartControl
        {
            get => chartControl;
            set => SetProperty(ref chartControl, value);
        }
        private WpfPlot chartControl = new WpfPlot();

        /// <summary>
        /// 工具标题
        /// </summary>
        public string ToolTitle
        {
            get => GetProperty(() => ToolTitle);
            set => SetProperty(() => ToolTitle, value);
        }

        /// <summary>
        /// 基础数据
        /// </summary>
        public object BasicsData
        {
            get => GetProperty(() => BasicsData);
            set => SetProperty(() => BasicsData, value);
        }

        /// <summary>
        /// 地址
        /// </summary>
        public string Address
        {
            get => GetProperty(() => Address);
            set => SetProperty(() => Address, value);
        }

        /// <summary>
        /// 长度
        /// </summary>
        public int Length
        {
            get => int.TryParse(LengthText, out var value) ? value : 0;
            set => LengthText = value.ToString();
        }

        /// <summary>保留用户的原始输入，避免 WPF 整型转换失败后继续按上一次的有效长度读取。</summary>
        public string LengthText
        {
            get => lengthText;
            set
            {
                if (SetProperty(ref lengthText, value)) OnPropertyChanged(nameof(Length));
            }
        }
        private string lengthText = "1";

        /// <summary>
        /// 数据
        /// </summary>
        public string Data
        {
            get => GetProperty(() => Data);
            set => SetProperty(() => Data, value);
        }

        /// <summary>
        /// 编码类型集合
        /// </summary>
        public ObservableCollection<ComboBoxModel> ComboBoxItemsSource
        {
            get => _ComboBoxItemsSource;
            set => SetProperty(ref _ComboBoxItemsSource, value);
        }
        private ObservableCollection<ComboBoxModel> _ComboBoxItemsSource = new ObservableCollection<ComboBoxModel>();

        /// <summary>
        /// 编码类型
        /// </summary>
        public ComboBoxModel ComboBoxSelectedItem
        {
            get => GetProperty(() => ComboBoxSelectedItem);
            set => SetProperty(() => ComboBoxSelectedItem, value);
        }

        /// <summary>
        /// 交互数据显示状态
        /// </summary>
        public Visibility InteractionVisibility
        {
            get => _interactionVisibility;
            set => SetProperty(ref _interactionVisibility, value);
        }
        private Visibility _interactionVisibility = Visibility.Visible;



        /// <summary>
        /// 信息事件
        /// </summary>
        public string InfoEvent
        {
            get => GetProperty(() => InfoEvent);
            set => SetProperty(() => InfoEvent, value);
        }

        /// <summary>
        /// 数据事件
        /// </summary>
        public string DataEvent
        {
            get => GetProperty(() => DataEvent);
            set => SetProperty(() => DataEvent, value);
        }

        /// <summary>
        /// 交互事件
        /// </summary>
        public string InteractionEvent
        {
            get => GetProperty(() => InteractionEvent);
            set => SetProperty(() => InteractionEvent, value);
        }

        #endregion

        #region 命令
        /// <summary>
        /// 信息清空
        /// </summary>
        public IAsyncRelayCommand InfoClear => p_InfoClear ??= new AsyncRelayCommand(InfoClearAsync);
        IAsyncRelayCommand? p_InfoClear;
        /// <summary>清空本页信息日志及尚未显示的消息。</summary>
        public async Task InfoClearAsync()
        {
            await uiMessage_InfoEvent.ClearAsync();
        }

        /// <summary>
        /// 数据清空
        /// </summary>
        public IAsyncRelayCommand DataClear => p_DataClear ??= new AsyncRelayCommand(DataClearAsync);
        IAsyncRelayCommand? p_DataClear;
        /// <summary>清空本页数据日志及尚未显示的消息。</summary>
        public async Task DataClearAsync()
        {
            await uiMessage_DataEvent.ClearAsync();
        }

        /// <summary>
        /// 交互清空
        /// </summary>
        public IAsyncRelayCommand InteractionClear => p_InteractionClear ??= new AsyncRelayCommand(InteractionClearAsync);
        IAsyncRelayCommand? p_InteractionClear;
        /// <summary>清空当前驱动的交互报文。</summary>
        public async Task InteractionClearAsync()
        {
            await uiMessage_InteractionEvent.ClearAsync();
        }

        /// <summary>
        /// 打开
        /// </summary>
        public IAsyncRelayCommand On => p_On ??= new AsyncRelayCommand(OnAsync);
        IAsyncRelayCommand? p_On;
        /// <summary>启动本页实例，成功后挂接数据和信息事件并更新指示灯。</summary>
        public async Task OnAsync()
        {
            IDaq? activeDaq = await GetActiveDaqAsync();
            if (activeDaq is null) return;
            var result = await activeDaq.OnAsync();
            if (Volatile.Read(ref disposed) != 0) return;
            await uiMessage_InfoEvent.ShowAsync(result.Message ?? string.Empty);
            if (result.Status)
            {
                activeDaq.OnInfoEventAsync -= Daq_OnInfoEventAsync;
                activeDaq.OnInfoEventAsync += Daq_OnInfoEventAsync;
                activeDaq.OnDataEventAsync -= Daq_OnDataEventAsync;
                activeDaq.OnDataEventAsync += Daq_OnDataEventAsync;

                await RegisterEventAsync(activeDaq);
            }

            DeviceStatusFlashing = (await activeDaq.GetStatusAsync()).Status;
            TabSelectedIndex = 1;
        }

        /// <summary>
        /// 关闭
        /// </summary>
        public IAsyncRelayCommand Off => p_Off ??= new AsyncRelayCommand(OffAsync);
        IAsyncRelayCommand? p_Off;
        /// <summary>停止本页实例，成功后解除事件并刷新状态。</summary>
        public async Task OffAsync()
        {
            IDaq? activeDaq = daq;
            if (activeDaq is null)
            {
                return;  // 未启动，无需关闭
            }
            var result = await activeDaq.OffAsync();
            await uiMessage_InfoEvent.ShowAsync(result.Message ?? string.Empty);
            if (result.Status)
            {
                activeDaq.OnInfoEventAsync -= Daq_OnInfoEventAsync;
                activeDaq.OnDataEventAsync -= Daq_OnDataEventAsync;
                DetachDriverLog();
            }

            DeviceStatusFlashing = (await activeDaq.GetStatusAsync()).Status;
            TabSelectedIndex = 1;
        }

        /// <summary>
        /// 读取
        /// </summary>
        public IAsyncRelayCommand Read => p_Read ??= new AsyncRelayCommand(ReadAsync);
        IAsyncRelayCommand? p_Read;
        /// <summary>按已校验的地址和长度读取数据并显示结果。</summary>
        public async Task ReadAsync()
        {
            if (!await ValidateAddressAsync()) return;
            IDaq? activeDaq = await GetActiveDaqAsync();
            if (activeDaq is null) return;
            Address address = OrganizationAddress();
            OperateResult result = await activeDaq.ReadAsync(address);
            await uiMessage_InfoEvent.ShowAsync(result.Message ?? string.Empty);
            if (result.Status)
                await uiMessage_InfoEvent.ShowAsync(result.ResultData.ToJson(true));

            DeviceStatusFlashing = (await activeDaq.GetStatusAsync()).Status;
            TabSelectedIndex = 1;
        }

        /// <summary>
        /// 写入
        /// </summary>
        public IAsyncRelayCommand Write => p_Write ??= new AsyncRelayCommand(WriteAsync);
        IAsyncRelayCommand? p_Write;
        /// <summary>根据当前数据类型和编码构建写入请求。</summary>
        public async Task WriteAsync()
        {
            if (!await ValidateAddressAsync(checkLength: false)) return;
            IDaq? activeDaq = await GetActiveDaqAsync();
            if (activeDaq is null) return;
            ConcurrentDictionary<string, WriteModel> pairs = new ConcurrentDictionary<string, WriteModel>();
            EncodingType encoding = (EncodingType)Enum.Parse(typeof(EncodingType), ComboBoxSelectedItem.Key);
            Model.@enum.DataType dataType = (Model.@enum.DataType)DataType;
            pairs.TryAdd(Address, new WriteModel(Data, dataType, encoding));
            await uiMessage_InfoEvent.ShowAsync((await activeDaq.WriteAsync(pairs)).Message ?? string.Empty);

            DeviceStatusFlashing = (await activeDaq.GetStatusAsync()).Status;
            TabSelectedIndex = 1;
        }

        /// <summary>
        /// 订阅
        /// </summary>
        public IAsyncRelayCommand Subscribe => p_Subscribe ??= new AsyncRelayCommand(SubscribeAsync);
        IAsyncRelayCommand? p_Subscribe;
        /// <summary>订阅当前目标，成功后切换到数据页，失败时显示原因。</summary>
        public async Task SubscribeAsync()
        {
            if (!await ValidateAddressAsync()) return;
            IDaq? activeDaq = await GetActiveDaqAsync();
            if (activeDaq is null) return;
            OperateResult result = await activeDaq.SubscribeAsync(OrganizationAddress());
            await uiMessage_InfoEvent.ShowAsync(result.Message ?? string.Empty);

            DeviceStatusFlashing = (await activeDaq.GetStatusAsync()).Status;
            TabSelectedIndex = result.Status ? 2 : 1;
        }

        /// <summary>
        /// 取消订阅
        /// </summary>
        public IAsyncRelayCommand UnSubscribe => p_UnSubscribe ??= new AsyncRelayCommand(UnSubscribeAsync);
        IAsyncRelayCommand? p_UnSubscribe;
        /// <summary>取消当前目标的订阅并刷新状态。</summary>
        public async Task UnSubscribeAsync()
        {
            if (!await ValidateAddressAsync()) return;
            IDaq? activeDaq = await GetActiveDaqAsync();
            if (activeDaq is null) return;
            OperateResult result = await activeDaq.UnSubscribeAsync(OrganizationAddress());
            await uiMessage_InfoEvent.ShowAsync(result.Message ?? string.Empty);

            DeviceStatusFlashing = (await activeDaq.GetStatusAsync()).Status;
            TabSelectedIndex = 1;
        }
        #endregion

        #region 事件

        /// <summary>
        /// 返回当前驱动，未配置时在信息页报告原因。
        /// </summary>
        private async Task<IDaq?> GetActiveDaqAsync()
        {
            if (Volatile.Read(ref disposed) != 0) return null;
            // 构造和赋值都在页面的 UI 线程上完成，未使用的页面不触发驱动的关闭流程。
            IDaq? activeDaq = daq ??= createDriver?.Invoke();
            if (activeDaq is null)
            {
                TabSelectedIndex = 1;
                await uiMessage_InfoEvent.ShowAsync(App.LanguageOperate.GetLanguageValue("请先选择驱动") ?? "请先选择驱动");
            }
            return activeDaq;
        }

        /// <summary>驱动成功启动或变更日志文件时，绑定实际的日志实例，避免重复订阅。</summary>
        private async Task RegisterEventAsync(IDaq activeDaq)
        {
            if (InteractionVisibility != Visibility.Visible || !(await activeDaq.GetStatusAsync()).Status)
                return;

            var next = (await activeDaq.GetBaseObjectAsync()).GetSource<BinaryCommunication>()?.LogNet;
            if (Volatile.Read(ref disposed) != 0) return;
            DetachDriverLog();
            if (next == null) return;
            next.BeforeSaveToFile += LogNet_BeforeSaveToFile;
            var previous = Interlocked.Exchange(ref driverLog, next);
            if (previous != null) previous.BeforeSaveToFile -= LogNet_BeforeSaveToFile;
            if (Volatile.Read(ref disposed) != 0) DetachDriverLog();
        }

        /// <summary>
        /// 底层日志保存前事件
        /// </summary>
        private void LogNet_BeforeSaveToFile(object? sender, Driver.LogNet.SnetEventArgs e)
        {
            string msg = e.SnetMessage.Text;
            if (msg.IsNullOrWhiteSpace() || Volatile.Read(ref disposed) != 0) return;
            // ShowAsync 仅同步入队，由当前页的消息处理器统一添加时间戳和换行。
            _ = uiMessage_InteractionEvent.ShowAsync(msg);
        }

        /// <summary>
        /// 数据事件
        /// </summary>
        private async Task Daq_OnDataEventAsync(object? sender, EventDataResult e)
        {
            if (e.GetDetails(out string? message, out ConcurrentDictionary<string, AddressValue>? data) && data is not null)
            {
                foreach (var item in data)
                {
                    await LogAddressValueAsync(item.Value, e.Message ?? string.Empty);
                }
            }
            else if (e.GetDetails(out message, out List<ConcurrentDictionary<string, AddressValue>>? datas) && datas is not null)
            {
                foreach (var items in datas)
                {
                    foreach (var item in items)
                    {
                        await LogAddressValueAsync(item.Value, e.Message ?? string.Empty);
                    }
                }
            }
        }

        /// <summary>
        /// 数据展示
        /// </summary>
        private async Task LogAddressValueAsync(AddressValue value, string message)
        {
            string valueStr = value.AddressDataType switch
            {
                Model.@enum.DataType.ByteArray when value.ResultValue is byte[] bytes => ByteHandler.ByteToHexString(bytes, ' '),
                _ when value.AddressDataType.ToString().Contains("Array") => value.ResultValue.ToJson(),
                _ => value.ResultValue?.ToString() ?? string.Empty
            };


            //添加图表数据
            switch (value.AddressDataType)
            {
                case Model.@enum.DataType.Byte:
                case Model.@enum.DataType.Double:
                case Model.@enum.DataType.Float:
                case Model.@enum.DataType.Single:
                case Model.@enum.DataType.Short:
                case Model.@enum.DataType.Int16:
                case Model.@enum.DataType.Ushort:
                case Model.@enum.DataType.UInt16:
                case Model.@enum.DataType.Int:
                case Model.@enum.DataType.Int32:
                case Model.@enum.DataType.Uint:
                case Model.@enum.DataType.UInt32:
                case Model.@enum.DataType.Long:
                case Model.@enum.DataType.Int64:
                case Model.@enum.DataType.Ulong:
                case Model.@enum.DataType.UInt64:
                    if (value.Quality == QualityType.Normal && value.OriginalValue != null &&
                        double.TryParse(value.OriginalValue.ToString(), out double point) && double.IsFinite(point))
                    {
                        // 在同一次 UI 调度内完成查找、建线及更新，避免与清空和关闭操作交叉。
                        await ChartControl.Dispatcher.InvokeAsync(() =>
                        {
                            if (Volatile.Read(ref disposed) != 0) return;
                            if (!chartOperate.DoesItExist(value.AddressName).Status &&
                                !chartOperate.Create(new() { SN = value.AddressName, Title = value.AddressName, TitleEN = value.AddressName }).Status)
                                return;
                            chartOperate.Update(value.AddressName, point);
                        });
                    }
                    break;
            }


            string logMessage = string.Format(App.LanguageOperate.GetLanguageValue("DaqSubscriptionLog") ?? "{0} {1} {2} {3} {4}",
                value.AddressName, valueStr, value.Quality, value.Message ?? message, value.Time);
            await uiMessage_DataEvent.ShowAsync(logMessage);
        }

        /// <summary>
        /// 信息事件
        /// </summary>
        private async Task Daq_OnInfoEventAsync(object? sender, EventInfoResult e)
        {
            if (e.Message == Core.handler.LanguageHandler.GetLanguageValue("日期已变更"))
            {
                IDaq? activeDaq = daq;
                if (activeDaq is not null)
                {
                    await RegisterEventAsync(activeDaq);
                }
            }
            else
            {
                await uiMessage_InfoEvent.ShowAsync(e.ToJson(true));
            }
        }
        #endregion

        #region 方法
        /// <summary>校验地址、编码及协议长度，拒绝向下转换时溢出的请求并展示本地化提示。</summary>
        private async Task<bool> ValidateAddressAsync(bool checkLength = true)
        {
            string? key = Address.IsNullOrWhiteSpace() ? "地址不能为空"
                : checkLength && (Length < 1 || Length > ushort.MaxValue) ? "DaqLengthInvalid"
                : !Enum.TryParse<EncodingType>(ComboBoxSelectedItem?.Key, out _) ? "DaqEncodingInvalid"
                : null;
            if (key == null) return true;
            TabSelectedIndex = 1;
            await uiMessage_InfoEvent.ShowAsync(App.LanguageOperate.GetLanguageValue(key) ?? key);
            return false;
        }

        /// <summary>
        /// 组织地址
        /// </summary>
        /// <returns></returns>
        private Address OrganizationAddress()
        {
            EncodingType encoding = (EncodingType)Enum.Parse(typeof(EncodingType), ComboBoxSelectedItem.Key);
            Model.@enum.DataType dataType = (Model.@enum.DataType)DataType;
            Address address = new Address();
            address.AddressArray = new List<AddressDetails>()
            {
                new AddressDetails()
                {
                    SN=ToolTitle,
                    AddressName = Address,
                    AddressDataType=dataType,
                    Length=Length.ToUshort(),
                    EncodingType=encoding,
                }
            };
            return address;
        }

        /// <summary>
        /// 设置对象
        /// </summary>
        public async Task SetObjectAsync(string tag)
        {
            InitBasicsData(tag);
            this.tag = tag;

            await LanguageHandler_OnLanguageEventAsync(null, null);

            //加载编码类型
            foreach (var item in typeof(EncodingType).EnumToList())
            {
                ComboBoxItemsSource.Add(new ComboBoxModel(item.Name, item.Value));
            }
            //下拉框默认值
            ComboBoxSelectedItem = ComboBoxItemsSource[0];

            // 图表操作
            chartOperate = await ChartOperate.InstanceAsync(new()
            {
                ChartControl = ChartControl,
                LineAdjust = true,
                LineRemove = true,
                DataRemove = true,
                YCrosshairText = true,
                XCrosshairText = true
            });
            chartOperate.On();
            chartOperate.SetTheme(SkinHandler.GetSkin());

            // 界面消息处理
            uiMessage_DataEvent.OnInfoEventAsync += (object? sender, Model.data.EventInfoResult e) => { DataEvent = e.Message ?? string.Empty; return Task.CompletedTask; };
            await uiMessage_DataEvent.StartAsync();
            uiMessage_InfoEvent.OnInfoEventAsync += (object? sender, Model.data.EventInfoResult e) => { InfoEvent = e.Message ?? string.Empty; return Task.CompletedTask; };
            await uiMessage_InfoEvent.StartAsync();
            uiMessage_InteractionEvent.OnInfoEventAsync += (object? sender, Model.data.EventInfoResult e) => { InteractionEvent = e.Message ?? string.Empty; return Task.CompletedTask; };
            await uiMessage_InteractionEvent.StartAsync();

            Core.handler.LanguageHandler.OnLanguageEventAsync -= LanguageHandler_OnLanguageEventAsync;
            Core.handler.LanguageHandler.OnLanguageEventAsync += LanguageHandler_OnLanguageEventAsync;
        }

        /// <summary>在切换界面语言时更新当前导航项的标题。</summary>
        private async Task LanguageHandler_OnLanguageEventAsync(object? sender, EventLanguageResult? e)
        {
            string title = (await Core.handler.LanguageHandler.GetLanguageAsync()) == LanguageType.zh ? " 调试工具" : " Debug Tool";
            ToolTitle = (await App.LanguageOperate.GetLanguageValueAsync(tag)) + title;
        }

        /// <summary>
        /// 初始化实例参数
        /// </summary>
        /// <param name="tag">名称</param>
        /// <returns></returns>
        private void InitBasicsData(string tag)
        {
            switch (tag)
            {
                case "OpcUa":
                    {
                        InteractionVisibility = Visibility.Collapsed;
                        var obj = new OpcUaClientData.Basics();
                        createDriver = () => new OpcUaClientOperate(obj);
                        BasicsData = obj;
                        break;
                    }
                case "OpcDa":
                    {
                        var obj = new OpcDaClientData.Basics();
                        InteractionVisibility = Visibility.Collapsed;
                        createDriver = () => new OpcDaClientOperate(obj);
                        BasicsData = obj;
                        break;
                    }
                case "OpcDaHttp":
                    {
                        InteractionVisibility = Visibility.Collapsed;
                        var obj = new OpcDaHttpClientData.Basics();
                        createDriver = () => new OpcDaHttpClientOperate(obj);
                        BasicsData = obj;
                        break;
                    }
                case "TEP":
                    {
                        InteractionVisibility = Visibility.Collapsed;
                        var obj = new TepMasterData.Basics();
                        createDriver = () => new TepMasterOperate(obj);
                        BasicsData = obj;
                        break;
                    }
                case "Sim":
                    {
                        InteractionVisibility = Visibility.Collapsed;
                        var obj = new SimData.Basics();
                        createDriver = () => new SimOperate(obj);
                        BasicsData = obj;
                        break;
                    }
                case "DB":
                    {
                        InteractionVisibility = Visibility.Collapsed;
                        var obj = new DBData.Basics();
                        createDriver = () => new DBOperate(obj);
                        BasicsData = obj;
                        break;
                    }
                case "性能测试":
                    {
                        InteractionVisibility = Visibility.Collapsed;
                        var obj = new PerformanceTestingData.Basics();
                        createDriver = () => new PerformanceTestingOperate(obj);
                        BasicsData = obj;
                        break;
                    }
                case "罗克韦尔":
                    {
                        var obj = new AllenBradleyData.Basics();
                        createDriver = () => new AllenBradleyOperate(obj);
                        BasicsData = obj;
                        break;
                    }
                case "倍福":
                    {
                        var obj = new BeckhoffData.Basics();
                        createDriver = () => new BeckhoffOperate(obj);
                        BasicsData = obj;
                        break;
                    }
                case "西蒙":
                    {
                        var obj = new CimonData.Basics();
                        createDriver = () => new CimonOperate(obj);
                        BasicsData = obj;
                        break;
                    }
                case "台达":
                    {
                        var obj = new DeltaData.Basics();
                        createDriver = () => new DeltaOperate(obj);
                        BasicsData = obj;
                        break;
                    }
                case "永宏":
                    {
                        var obj = new FatekData.Basics();
                        createDriver = () => new FatekOperate(obj);
                        BasicsData = obj;
                        break;
                    }
                case "富士":
                    {
                        var obj = new FujiData.Basics();
                        createDriver = () => new FujiOperate(obj);
                        BasicsData = obj;
                        break;
                    }
                case "通用电气":
                    {
                        var obj = new GEData.Basics();
                        createDriver = () => new GEOperate(obj);
                        BasicsData = obj;
                        break;
                    }
                case "汇川":
                    {
                        var obj = new InovanceData.Basics();
                        createDriver = () => new InovanceOperate(obj);
                        BasicsData = obj;
                        break;
                    }
                case "英威腾":
                    {
                        var obj = new InvtData.Basics();
                        createDriver = () => new InvtOperate(obj);
                        BasicsData = obj;
                        break;
                    }
                case "基恩士":
                    {
                        var obj = new KeyenceData.Basics();
                        createDriver = () => new KeyenceOperate(obj);
                        BasicsData = obj;
                        break;
                    }
                case "LSis":
                    {
                        var obj = new LSisData.Basics();
                        createDriver = () => new LSisOperate(obj);
                        BasicsData = obj;
                        break;
                    }
                case "麦格米特":
                    {
                        var obj = new MegMeetData.Basics();
                        createDriver = () => new MegMeetOperate(obj);
                        BasicsData = obj;
                        break;
                    }
                case "三菱":
                    {
                        var obj = new MitsubishiData.Basics();
                        createDriver = () => new MitsubishiOperate(obj);
                        BasicsData = obj;
                        break;
                    }
                case "Modbus":
                    {
                        var obj = new ModbusData.Basics();
                        createDriver = () => new ModbusOperate(obj);
                        BasicsData = obj;
                        break;
                    }
                case "欧姆龙":
                    {
                        var obj = new OmronData.Basics();
                        createDriver = () => new OmronOperate(obj);
                        BasicsData = obj;
                        break;
                    }
                case "松下":
                    {
                        var obj = new PanasonicData.Basics();
                        createDriver = () => new PanasonicOperate(obj);
                        BasicsData = obj;
                        break;
                    }
                case "电力通讯规约":
                    {
                        var obj = new PQDIFData.Basics();
                        createDriver = () => new PQDIFOperate(obj);
                        BasicsData = obj;
                        break;
                    }
                case "西门子":
                    {
                        var obj = new SiemensData.Basics();
                        createDriver = () => new SiemensOperate(obj);
                        BasicsData = obj;
                        break;
                    }
                case "丰田":
                    {
                        var obj = new ToyotaData.Basics();
                        createDriver = () => new ToyotaOperate(obj);
                        BasicsData = obj;
                        break;
                    }
                case "丰炜":
                    {
                        var obj = new VigorData.Basics();
                        createDriver = () => new VigorOperate(obj);
                        BasicsData = obj;
                        break;
                    }
                case "维控":
                    {
                        var obj = new WeConData.Basics();
                        createDriver = () => new WeConOperate(obj);
                        BasicsData = obj;
                        break;
                    }
                case "信捷":
                    {
                        var obj = new XinJEData.Basics();
                        createDriver = () => new XinJEOperate(obj);
                        BasicsData = obj;
                        break;
                    }
                case "山武":
                    {
                        var obj = new YamatakeData.Basics();
                        createDriver = () => new YamatakeOperate(obj);
                        BasicsData = obj;
                        break;
                    }
                case "安川":
                    {
                        var obj = new YaskawaData.Basics();
                        createDriver = () => new YaskawaOperate(obj);
                        BasicsData = obj;
                        break;
                    }
                case "横河":
                    {
                        var obj = new YokogawaData.Basics();
                        createDriver = () => new YokogawaOperate(obj);
                        BasicsData = obj;
                        break;
                    }
                case "图尔克":
                    {
                        var obj = new TurckData.Basics();
                        createDriver = () => new TurckOperate(obj);
                        BasicsData = obj;
                        break;
                    }
                case "理化":
                    {
                        var obj = new RKCData.Basics();
                        createDriver = () => new RKCOperate(obj);
                        BasicsData = obj;
                        break;
                    }
                case "自由协议":
                    {
                        var obj = new FreedomData.Basics();
                        createDriver = () => new FreedomOperate(obj);
                        BasicsData = obj;
                        break;
                    }
                case "发那科":
                    {
                        var obj = new Snet.Fanuc.FanucData.Basics();
                        createDriver = () => new Snet.Fanuc.FanucOperate(obj);
                        BasicsData = obj;
                        break;
                    }
                case "科伺":
                    {
                        var obj = new KossiData.Basics();
                        createDriver = () => new KossiOperate(obj);
                        BasicsData = obj;
                        break;
                    }
                case "东方马达":
                    {
                        var obj = new OrientalMotorData.Basics();
                        createDriver = () => new OrientalMotorOperate(obj);
                        BasicsData = obj;
                        break;
                    }
                case "宇电":
                    {
                        var obj = new YuDianData.Basics();
                        createDriver = () => new YuDianOperate(obj);
                        BasicsData = obj;
                        break;
                    }
            }
        }


        /// <summary>在驱动对象释放前断开交互报文回调，避免重复打开后向旧日志写入。</summary>
        private void DetachDriverLog()
        {
            var previous = Interlocked.Exchange(ref driverLog, null);
            if (previous != null) previous.BeforeSaveToFile -= LogNet_BeforeSaveToFile;
        }

        /// <summary>结束页签对驱动、交互日志和参数工厂的持有。</summary>
        private void DetachEvents()
        {
            createDriver = null;
            DetachDriverLog();
            if (daq == null) return;
            daq.OnInfoEventAsync -= Daq_OnInfoEventAsync;
            daq.OnDataEventAsync -= Daq_OnDataEventAsync;
        }

        /// <summary>同步释放本页驱动、图表和日志处理器。</summary>
        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0) return;
            Core.handler.LanguageHandler.OnLanguageEventAsync -= LanguageHandler_OnLanguageEventAsync;
            DetachEvents();
            using (uiMessage_InteractionEvent)
            using (uiMessage_InfoEvent)
            using (uiMessage_DataEvent)
            using (chartOperate)
                daq?.Dispose();
            GC.SuppressFinalize(this);
        }

        /// <summary>解除静态语言订阅并等待本页持有的服务和日志处理器释放。</summary>
        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0) return;
            Core.handler.LanguageHandler.OnLanguageEventAsync -= LanguageHandler_OnLanguageEventAsync;
            DetachEvents();
            try
            {
                if (daq != null) await daq.DisposeAsync();
            }
            finally
            {
                await Task.WhenAll(chartOperate?.DisposeAsync().AsTask() ?? Task.CompletedTask,
                    uiMessage_DataEvent.DisposeAsync().AsTask(), uiMessage_InfoEvent.DisposeAsync().AsTask(),
                    uiMessage_InteractionEvent.DisposeAsync().AsTask());
            }
            GC.SuppressFinalize(this);
        }
        #endregion
    }
}
