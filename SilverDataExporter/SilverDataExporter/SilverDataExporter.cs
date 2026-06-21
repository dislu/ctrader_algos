using System;
using System.IO;
using cAlgo.API;

namespace cAlgo.Robots
{
   [Robot(TimeZone = TimeZones.UTC, AccessRights = AccessRights.FullAccess)]
    public class SilverDataExporter : Robot
    {
        private string _path;

        protected override void OnStart()
        {
            // Create file path (ensure the folder C:\MLData exists)
            _path = @"D:\SilverData\" + SymbolName + "_1Min.csv";
            
            // Write Header
            File.WriteAllText(_path, "Date,Open,High,Low,Close,Volume\n");
        }

        protected override void OnBar()
        {
            var bar = Bars.Last(1);
            string line = string.Format("{0:yyyy.MM.dd HH:mm},{1},{2},{3},{4},{5}\n",
                bar.OpenTime, bar.Open, bar.High, bar.Low, bar.Close, bar.TickVolume);
            
            File.AppendAllText(_path, line);
        }
    }
}