using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox.ModAPI;
using VRage.Game.Components;
using VRage.Game.ModAPI;
using VRage.Utils;

namespace Digi.Experiments
{
    [MySessionComponentDescriptor(MyUpdateOrder.AfterSimulation)]
    public class Example_CustomContractsGlobalCallbacks : MySessionComponentBase
    {
        // just an example of the kind of structure one might use, filling it is not part of this example though!
        Dictionary<long, IMyContractCustom> Contracts = new Dictionary<long, IMyContractCustom>();

        int RunTestsCountdown = 60 * 3;

        public override void BeforeStart()
        {
            CustomContractsHelper.Register_CustomCanActivateContract(ExampleCanActivate);
            CustomContractsHelper.Register_CustomFinishCondition(ExampleFinishCondition);
            CustomContractsHelper.Register_CustomNeedsUpdate(ExampleNeedsUpdate);
        }

        protected override void UnloadData()
        {
            // no need to unregister these because the API will clear them on world unload
        }

        public override void UpdateAfterSimulation()
        {
            if(RunTestsCountdown > 0 && --RunTestsCountdown == 0)
                CustomContractsHelper.Tester.RunTests();
        }

        MyActivationCustomResults ExampleCanActivate(long contractId, long identityId)
        {
            if(CustomContractsHelper.Tester.Active) return CustomContractsHelper.Tester.ForCanActivate();

            IMyContractCustom contract;
            if(Contracts.TryGetValue(contractId, out contract))
            {
                // custom checks...
                return MyActivationCustomResults.Success;
            }

            return MyActivationCustomResults.Success; // important for unhandled contracts
        }

        bool ExampleFinishCondition(long conditionId, long contractId)
        {
            if(CustomContractsHelper.Tester.Active) return CustomContractsHelper.Tester.ForFinishCondition(conditionId, contractId);

            IMyContractCustom contract;
            if(Contracts.TryGetValue(contractId, out contract))
            {
                // custom checks...
                return true;
            }

            return false; // important for unhandled contracts
        }

        bool ExampleNeedsUpdate(long contractId)
        {
            if(CustomContractsHelper.Tester.Active) return CustomContractsHelper.Tester.ForNeedsUpdate(contractId);

            IMyContractCustom contract;
            if(Contracts.TryGetValue(contractId, out contract))
            {
                // custom checks...
                return true;
            }

            return false; // important for unhandled contracts
        }
    }

    internal class CustomContractsHelper
    {
        /// <summary>
        /// Parameters: ContractId, IdentityId, result
        /// <para>In your callback always return <see cref="MyActivationCustomResults.Success"/> for unhandled contracts.</para>
        /// </summary>
        internal static void Register_CustomCanActivateContract(Func<long, long, MyActivationCustomResults> callback)
        {
            if(callback == null) throw new ArgumentNullException(nameof(callback));

            var API = MyAPIGateway.ContractSystem;
            var existing = API.CustomCanActivateContract; // required as a variable!
            if(existing == null)
                API.CustomCanActivateContract = callback;
            else
                API.CustomCanActivateContract = (contractId, identityId) =>
                {
                    MyActivationCustomResults res = existing.Invoke(contractId, identityId);
                    if(res != MyActivationCustomResults.Success)
                        return res;
                    else
                        return callback.Invoke(contractId, identityId);
                };

            RegisteredCanActivate = true;
        }

        /// <summary>
        /// Parameters: ConditionId, ContractId, shouldFinish
        /// <para>In your callback always return false for unhandled contracts.</para>
        /// </summary>
        internal static void Register_CustomFinishCondition(Func<long, long, bool> callback)
        {
            if(callback == null) throw new ArgumentNullException(nameof(callback));

            var API = MyAPIGateway.ContractSystem;
            var existing = API.CustomFinishCondition; // required as a variable!
            if(existing == null)
                API.CustomFinishCondition = callback;
            else
                API.CustomFinishCondition = (conditionId, contractId) =>
                {
                    return existing.Invoke(conditionId, contractId) || callback.Invoke(conditionId, contractId);
                };

            RegisteredFinishCondition = true;
        }

        /// <summary>
        /// Parameters: ContractId, shouldUpdate
        /// <para>In your callback always return false for unhandled contracts.</para>
        /// </summary>
        internal static void Register_CustomNeedsUpdate(Func<long, bool> callback)
        {
            if(callback == null) throw new ArgumentNullException(nameof(callback));

            var API = MyAPIGateway.ContractSystem;
            var existing = API.CustomNeedsUpdate; // required as a variable!
            if(existing == null)
                API.CustomNeedsUpdate = callback;
            else
                API.CustomNeedsUpdate = (contractId) =>
                {
                    return existing.Invoke(contractId) || callback.Invoke(contractId);
                };

            RegisteredNeedsUpdate = true;
        }

        static bool RegisteredCanActivate = false;
        static bool RegisteredFinishCondition = false;
        static bool RegisteredNeedsUpdate = false;

        /// <summary>
        /// Optional tests to ensure the callbacks are working properly and differentiates states based on contractId.
        /// </summary>
        internal class Tester
        {
            public static bool Active { get; private set; } = false;
            static bool TestsRan = false;

            /// <summary>
            /// Preferably run a few seconds after the game starts updating. But only ONCE.
            /// </summary>
            internal static void RunTests()
            {
                if(!MyAPIGateway.Session.IsServer) return; // singleplayer/player-host/server only

                if(TestsRan) throw new Exception("CustomContractsHelper.Tester.RunTests() should not be repeated");

                TestsRan = true;
                MyLog.Default.WriteLine($"Testing custom contracts global callbacks: CanActivate:[{(RegisteredCanActivate ? "X" : " ")}], FinishCondition:[{(RegisteredFinishCondition ? "X" : " ")}], NeedsUpdate:[{(RegisteredNeedsUpdate ? "X" : " ")}]");

                if(!RegisteredCanActivate && !RegisteredFinishCondition && !RegisteredNeedsUpdate)
                {
                    MyLog.Default.WriteLine("Nothing to test.");
                    return;
                }

                var API = MyAPIGateway.ContractSystem;

                if(RegisteredCanActivate && API.CustomCanActivateContract == null) throw new Exception("Unexpected for ContractSystem.CustomCanActivateContract to be null");
                if(RegisteredFinishCondition && API.CustomFinishCondition == null) throw new Exception("Unexpected for ContractSystem.CustomFinishCondition to be null");
                if(RegisteredNeedsUpdate && API.CustomNeedsUpdate == null) throw new Exception("Unexpected for ContractSystem.CustomNeedsUpdate to be null");

                Active = true;
                try
                {
                    if(RegisteredCanActivate)
                        if((int)API.CustomCanActivateContract?.Invoke(0, 0) != 999)
                            throw new Exception(ErrorMessageFor(API.CustomCanActivateContract, nameof(API.CustomCanActivateContract)));

                    // two calls required to make sure there isn't a mod that just returns the same value for all
                    if(RegisteredFinishCondition)
                        if(API.CustomFinishCondition?.Invoke(0, 0) != true || API.CustomFinishCondition?.Invoke(0, int.MinValue) != false)
                            throw new Exception(ErrorMessageFor(API.CustomFinishCondition, nameof(API.CustomFinishCondition)));

                    if(RegisteredNeedsUpdate)
                        if(API.CustomNeedsUpdate?.Invoke(0) != true || API.CustomNeedsUpdate?.Invoke(int.MinValue) != false)
                            throw new Exception(ErrorMessageFor(API.CustomNeedsUpdate, nameof(API.CustomNeedsUpdate)));
                }
                finally
                {
                    Active = false;
                }

                MyLog.Default.WriteLine("Tests finished, no problems found.");
            }

            static string ErrorMessageFor(Delegate del, string name)
            {
                var delegates = string.Join("\n", del.GetInvocationList().Select(d => $"target: {d.Target}; method: {d.Method}"));
                return $"ContractSystem.{name} is not properly handled by other mods! Delegates list:\n{delegates}";
            }

            /// <summary>
            /// Return this in your callback if <see cref="Active"/> is true.
            /// </summary>
            public static MyActivationCustomResults ForCanActivate() => (MyActivationCustomResults)999;

            /// <summary>
            /// Return this in your callback if <see cref="Active"/> is true.
            /// </summary>
            public static bool ForFinishCondition(long conditionId, long contractId) => contractId != int.MinValue;

            /// <summary>
            /// Return this in your callback if <see cref="Active"/> is true.
            /// </summary>
            public static bool ForNeedsUpdate(long contractId) => contractId != int.MinValue;
        }
    }
}
