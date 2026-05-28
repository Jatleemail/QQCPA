using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace SageLightApplication.Lib.Animation
{
    public class UserControlMove
    {
        //定义一个timer用以定时运行动画效果
        private static DispatcherTimer _anDTimer = new DispatcherTimer();
        //纪录总共有多少个动画任务
        private int _anCount = 0;

        //记录动画开始日期
        private DateTime _beginTime = new DateTime();

        //记录要实现动画的控件
        private UserControl _fControl;

        //记录开始位置
        private Thickness _BMargin = new Thickness();

        //记录动画时间
        private long _MoveN = new long();

        //纪录改变位置
        private double _MoveX = new double();
        private double _MoveY = new double();
        private double _MoveFX = new double();
        private double _MoveFY = new double();
 
        public UserControlMove()
        {
            
        }

        /// <summary>
        /// 提供把控件从一个位置移动到另一个位置的标准方法
        /// </summary>
        /// <param name="control">要改变位置的控件</param>
        /// <param name="BeginMargin">控件的起始位置</param>
        /// <param name="EndMargin">控件的结束位置</param>
        /// <param name="UseTime">移动所需时间 以毫秒为单位</param>
        public void MoveControl(UserControl control, Thickness BeginMargin , Thickness EndMargin, long UseTime)
        {
            _fControl = control;

            _MoveN = UseTime;
            
            _MoveX = EndMargin.Left - BeginMargin.Left;
            _MoveY = EndMargin.Top - BeginMargin.Top;
            _MoveFX = EndMargin.Right  - BeginMargin.Right;
            _MoveFY = EndMargin.Bottom - BeginMargin.Bottom;
            _BMargin = BeginMargin;

            control.Margin = _BMargin;

            IntClass(); 
        }

       /// <summary>
        /// 提供把控件从一个位置移动到另一个位置的标准方法
       /// </summary>
        /// <param name="control">要改变位置的控件</param>
        /// <param name="BeginLeft">控件的起始位置x坐标</param>
        /// <param name="BeginTop">控件的起始位置y坐标</param>
        /// <param name="EndLeft">控件的结束位置x坐标</param>
        /// <param name="EndTop">控件的结束位置y坐标</param>
        /// <param name="UseTime">移动所需时间 以毫秒为单位</param>
        public void MoveControl(UserControl control, double BeginLeft, double BeginTop, double EndLeft, double EndTop, long UseTime)
        {
            _fControl = control;

            _MoveN = UseTime;
           
            _MoveX = EndLeft - BeginLeft;
            _MoveY = EndTop - BeginTop;
            _MoveFX = -_MoveX;
            _MoveFY = -_MoveY;

            //将位置信息转换成margin格式
            _BMargin = new Thickness(BeginLeft, BeginTop, control.Margin.Right - (BeginLeft - control.Margin.Left), control.Margin.Bottom - (BeginTop - control.Margin.Top));

            control.Margin = _BMargin;

            IntClass(); 

        }

        private void IntClass()
        {
            //记录开始日期并创建timer
            _beginTime = DateTime.Now;

            if (_anCount == 0)
            {
                _anDTimer.Interval = new TimeSpan(0, 0, 0, 0, 1);

                _anDTimer.Tick += new EventHandler(this.MoveShow);

                _anDTimer.Start();

                _anCount++;
            }
            else
            {
                _anDTimer.Tick += new EventHandler(this.MoveShow);

                _anCount++;
            }
        }

        private void MoveShow(object s, EventArgs args)
        {
            //用以计算的临时变量
            double leftc = new double();
            double topc = new double();
            double rightc = new double();
            double bottomc = new double();
            double tempdub = new double();
       
            TimeSpan timec = new TimeSpan ();

            //计算现在距离动画开始的时间差
            timec=DateTime.Now - _beginTime;

            //如果时间差大于动画时间则停止动画
   
                if (timec.TotalMilliseconds >= _MoveN)
                {
                    _anCount--;
                    if (_anCount == 0)
                    {
                        _anDTimer.Stop();
                    }
                    _anDTimer.Tick -= new EventHandler(MoveShow);

                    leftc = _BMargin.Left + _MoveX;
                    topc = _BMargin.Top + _MoveY;
                    rightc = _BMargin.Right + _MoveFX;
                    bottomc = _BMargin.Bottom + _MoveFY;
                }
                else
                {
                    //计算现在时间处于动画时间的百分比
                    tempdub = timec.TotalMilliseconds / _MoveN;

                    //做抛物线以做出速度渐变效果
                    if (tempdub < 0.5)
                    {
                        tempdub = 2 * Math.Pow(tempdub, 2);

                    }
                    else
                    {
                        tempdub = -2 * Math.Pow(tempdub, 2) + 4 * tempdub - 1;
                    }

                    leftc = _BMargin.Left + _MoveX * tempdub;
                    topc = _BMargin.Top + _MoveY * tempdub;
                    rightc = _BMargin.Right + _MoveFX * tempdub;
                    bottomc = _BMargin.Bottom + _MoveFY * tempdub;
                }


                //调整需要实现动画效果的控件的位置
                _fControl.Margin = new Thickness(leftc, topc, rightc, bottomc);
        }
    }
}
