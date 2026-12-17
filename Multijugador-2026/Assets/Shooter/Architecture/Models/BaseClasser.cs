using NetBanana.Sync;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Shooter.Architecture.Assets.Shooter.Architecture.Models
{
    public interface A
    {
    }
    class BaseClasser : A
    {
        [Net(0)]float data;
    }

    class BClasser : BaseClasser
    {
        [Net(1)] int number;
        [Net(2)] string name;
    }

    class AClasser : BaseClasser
    {
        [Net(1)] double name;
    }
}
