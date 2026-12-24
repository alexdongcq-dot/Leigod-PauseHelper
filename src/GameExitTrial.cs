using System;
using System.Threading;
class GameExitTrial {
    static void Main(string[] args) {
        Thread.Sleep(args.Length==1 ? int.Parse(args[0]) : 8000);
    }
}
