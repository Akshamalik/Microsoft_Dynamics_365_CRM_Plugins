using System;

namespace LearnConsole1
{
    class Program
    {
        static void Main(string[] args)
        {
            String name = Console.ReadLine();
            Console.WriteLine(name);
            Console.Write("Hey");
            Console.WriteLine("Hello World");
            //Console.Beep();
            //type casting
            double a = 3.14;
            int b = Convert.ToInt32(a);
            Console.WriteLine(b);
            Console.WriteLine(b.GetType());
            Random random = new Random();
            int num=random.Next(1,7);
            //random no btwn 0 and 1
            //double numD = random.NextDouble();
            Console.WriteLine(num);
            Console.ReadKey();
        }
    }
}
