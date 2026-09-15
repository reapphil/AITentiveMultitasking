namespace AutoUI26
{
    using Parlot.Fluent;
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using Unity.Collections;
    using Unity.Jobs;
    using Unity.MLAgents;
    using Unity.MLAgents.Sensors;
    using UnityEngine;
    using UnityEngine.UI;


    public class DrivingAgentHumanCognition : DrivingAgent, ICRTask
    {
        [field: SerializeField, Tooltip("Update period of the location probabilities of the car over the x.axis."), ProjectAssign(Header = "Human Cognition Model")]
        public float UpdatePeriod { get; set; } = 0.1f;

        [field: SerializeField, Tooltip("Defines how much samples should be taken to calculate the probability distributions."), ProjectAssign]
        public int NumberOfSamples { get; set; } = 100;

        [field: SerializeField, Tooltip("Sigma value used for the calculation of the normal distribution of the location probabilities."), ProjectAssign]
        public double Sigma { get; set; } = 0.1;

        [field: SerializeField, Tooltip("Describes O(s,a,o) of the formula b`(s_) = O(s_,a,o) SUM(s_e_S){ T(s,a,s_)*b(s)}."), ProjectAssign]
        public double ObservationProbability { get; set; } = 0.9;

        [field: SerializeField, Tooltip("Specify the number of bins in which the lanes should be divided."), ProjectAssign]
        public int NumberOfBins { get; set; } = 1000;

        [field: SerializeField, Tooltip("Observation is active for this agent independent of the focus/supervisor agent."), ProjectAssign]
        public bool FullVision { get; set; } = false;

        [field: SerializeField, Tooltip("Visualizes the current belief position of the car (gray car) and the observed speed limit."), ProjectAssign]
        public bool ShowBeliefState { get; set; }

        [field: SerializeField, Tooltip("If true, a velocity sample from the normal distribution using SigmaMean is used for the car probability update instead of the true velocity.."), ProjectAssign]
        public bool UseSampleVelocity { get; set; }

        [field: SerializeField, Tooltip("Sigma value used for the calculation of the mean value which is used to calculate the normal distribution of the location probabilities."), ProjectAssign, Hidden(FieldName = "UseSampleVelocity")]
        public double SigmaMean { get; set; } = 0.01;

        [field: SerializeField, Tooltip("If true, the agent uses the last observed velocity instead of the current velocity. This assumes that the agent does not directly observe or account for the immediate effects of its steering actions on velocity."), ProjectAssign, Hidden(FieldName = "UseSampleVelocity")]
        public bool UseEstimatedVelocity { get; set; }

        [field: SerializeField, Tooltip("If true, information about rewards are logged."), ProjectAssign]
        public bool LogRewardDetails { get; set; } = false;

        [field: SerializeField]
        public Text SpeedText { get; set; }


        private const float RANGEMIN = -6.5f;

        private const float RANGEMAX = 6.5f;

        private const float NULLOBSERVATIONPENALTY = 0.3f;

        private VisionAgent _visionAgent;

        private float _estimatedVelocity;

        private double _currentSigmaMean = 0;

        protected double[] _carLocationProbabilities;

        private float _updateTimer = 0.0f;

        private System.Random _rand;

        private GameObject _beliefCarPosition;

        private float _entropy01;

        private bool? _isVisible = null;


        public virtual bool IsVisible
        {
            get
            {
                if (_isVisible != null)
                {
                    return _isVisible.Value;
                }

                if (FullVision)
                {
                    return true;
                }
                else
                {
                    if (UseVisionAgent)
                    {
                        if (GetPixelVisionAgent() != null)
                        {
                            return GetRoadGameObjectAtGaze() != null;
                        }

                        return FocusStateSpace.Encoding[0] == 1;
                    }
                    else
                    {
                        return IsActive;
                    }
                }
            }

            set
            {
                _isVisible = value;
            }
        }

        //returns bin for the position with the highest probability
        public float GetCarBeliefPositionOnXAxis()
        {
            if (_carLocationProbabilities == null)
            {
                return 0;
            }

            return PositionConverter.BinToContinuousValue(GetCarBeliefBin(), RANGEMIN, RANGEMAX, NumberOfBins);
        }

        public double[] GetLocationProbabilities()
        {
            return _carLocationProbabilities;
        }

        public void AddBeliefObservationsToSensor(VectorSensor sensor)
        {
            sensor.AddObservation(1-_entropy01);
            sensor.AddObservation(new Vector3(GetCarBeliefPositionOnXAxis(), transform.position.y, transform.position.z)); // needed to observe a potential crash
            sensor.AddObservation(_estimatedVelocity);
        }

        public override void CollectObservations(VectorSensor sensor)
        {
            sensor.AddObservation(_estimatedVelocity);
            sensor.AddObservation(new Vector3(GetProjectedCarPositionIn(_projectionTravelTime).x, transform.position.y, transform.position.z));
            sensor.AddOneHotObservation((int)GameManager.CurrentObservedTargetLane, 3);
            sensor.AddObservation(GameManager.CurrentObservedDistanceToOverheadSign); //needed to decide when to change lanes (e.g. should lane be changed when distance is 100 units or only at 0 units)
            sensor.AddObservation((int)CarSpeed);
            sensor.AddObservation(GameManager.CurrentObservedTargetSpeed);
            sensor.AddObservation(GameManager.CurrentObservedDistanceToSpeedSign); //needed to decide when to adapt speed (e.g. should speed already adapted when distance is 100 units or only at 0 units)
            sensor.AddObservation(1-_entropy01);
            sensor.AddObservation(IsVisible);
            sensor.AddObservation(CarController.engineRPMRaw);

            //Debug.Log($"Target Position: {(int)GameManager.GetClosestPointOnLineSegment(gameObject.transform.position).x}\t Target Lane: {(int)GameManager.CurrentObservedTargetPosition}\t Position: {(int)GetProjectedCarPositionIn(PROJECTIONTRAVELTIME).x}\t Target Speed: {(int)GameManager.CurrentObservedTargetSpeed}\t Speed: {(int)CarSpeed}\t Distance Overhead Sign:{GameManager.CurrentObservedDistanceToOverheadSign}\t Distance Speed Sign:{GameManager.CurrentObservedDistanceToSpeedSign}");
        }

        public override void OnEpisodeBegin()
        {
            base.OnEpisodeBegin();

            GameManager.CurrentObservedTargetLane = GameManager.GetTargetLane(this.gameObject).Value;
            GameManager.CurrentObservedTargetSpeed = GameManager.CurrentTargetSpeed;

            InitializeCarLocationProbabilities(NumberOfBins, RANGEMIN, RANGEMAX);

            _beliefCarPosition.transform.localPosition = new Vector3(GetCarBeliefPositionOnXAxis(), transform.localPosition.y, transform.localPosition.z);

            if (ShowBeliefState)
            {
                ConfigurableJoint hoodCameraJoint = transform.GetChildByName("HoodCamera").gameObject.GetComponent<ConfigurableJoint>();
                hoodCameraJoint.autoConfigureConnectedAnchor = false;
                hoodCameraJoint.connectedAnchor = new Vector3(0, 2, -7);
            }
        }


        protected new void Awake()
        {
            base.Awake();

            _rand = new System.Random();
            _estimatedVelocity = 0;
            _visionAgent = gameObject.GetFirstParentWithEnabledComponent<VisionAgent>();
            if ( _visionAgent != null ) _visionAgent.NullObservationPenalty = NULLOBSERVATIONPENALTY;

            _beliefCarPosition = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            _beliefCarPosition.transform.SetParent(transform.parent);
            _beliefCarPosition.GetComponent<SphereCollider>().enabled = false;
            _beliefCarPosition.GetComponent<Renderer>().enabled = false;

            if (ShowBeliefState)
            {
                _beliefCarPosition.GetComponent<Renderer>().enabled = true;
                SpeedText.transform.parent.parent.gameObject.SetActive(true);
            }
            else
            {
                GetComponent<ProbabilityBarChart>().enabled = false;
            }
        }

        protected override void SetRewards()
        {
            float reward = GetReward();
            float focusAgentReward = reward >= 0 ? reward * GetVisionFactor() : reward * (1 - GetVisionFactor());

            TaskRewardForFocusAgent.Enqueue((focusAgentReward, Priority));
            TaskRewardForSupervisorAgent.Enqueue((reward, Priority));
            SetReward(reward);
        }


        private float GetVisionFactor()
        {
            float carPositionFactor = (1 - _entropy01) * 0.5f;
            float targetLaneFactor = GameManager.WasNextTargetLaneObserved || GameManager.WasCurrentTargetLaneObserved ? 0.25f : 0;
            float targetSpeedFactor = GameManager.WasNextTargetSpeedObserved || GameManager.WasCurrentTargetSpeedObserved ? 0.25f : 0;

            float factor = carPositionFactor + targetLaneFactor + targetSpeedFactor;

            if (LogRewardDetails)
            {
                Debug.Log($"[Reward Debug] Driving Reward = {GetReward()}; Vision Factor = {factor}; Entropy01 = {_entropy01}; Probability of Car Position Bin: {GetCarPositionProbability()}; Composition: Car Position = {carPositionFactor}, Target Lane Observation = {targetLaneFactor}, Target Speed Observation: {targetSpeedFactor}");
            }

            return factor;
        }

        private PixelVisionAgent GetPixelVisionAgent()
        {
            return _visionAgent != null && _visionAgent is PixelVisionAgent ? (PixelVisionAgent)_visionAgent : null;
        }

        private bool IsFocusedByPixelVisionAgent()
        {
            return GetPixelVisionAgent() && ReferenceEquals(GetPixelVisionAgent().FocusedTask, this);
        }

        private void UpdateCurrentGoal()
        {
            if (IsFocusedByPixelVisionAgent())
            {
                UpdateCurrentGoalPixelVisionAgent();
            }
            else if (IsVisible)
            {
                UpdateCurrentGoalFocusAgent();
            }   
        }

        private void UpdateProjectionTravelTime()
        {
            if (IsFocusedByPixelVisionAgent())
            {
                GameObject gameObject = GetRoadGameObjectAtGaze();

                if (gameObject != null)
                {
                    _projectionTravelTime = GetTimeToReachObjectZ(gameObject);
                }
                else
                {
                    _projectionTravelTime = 0;
                }
            }
        }

        private GameObject GetRoadGameObjectAtGaze()
        {
            return GetPixelVisionAgent().ObjectsAtGaze.FirstOrDefault(x => x != null && x.name == "RoadTile(Clone)");
        }

        private GameObject GetProjectionAtGaze()
        {
            return GetPixelVisionAgent().ObjectsAtGaze.FirstOrDefault(x => x != null && x.name == "GhostCar");
        }

        private void UpdateCurrentGoalPixelVisionAgent()
        {
            List<GameObject> observedObjects = GetPixelVisionAgent().ObjectsAtGaze;

            GameManager.UpdateCurrentObservedTargetSpeed(this.gameObject, observedObjects);
            GameManager.UpdateCurrentObservedTargetPosition(this.gameObject, observedObjects);
            GameManager.UpdateCurrentObservedDistanceToOverheadSign(this.gameObject, observedObjects);
            GameManager.UpdateCurrentObservedDistanceToSpeedSign(this.gameObject, observedObjects);
        }

        private void UpdateCurrentGoalFocusAgent()
        {
            GameManager.UpdateCurrentObservedTargetSpeed(this.gameObject);
            GameManager.UpdateCurrentObservedTargetPosition(this.gameObject);
            GameManager.UpdateCurrentObservedDistanceToOverheadSign(this.gameObject);
            GameManager.UpdateCurrentObservedDistanceToSpeedSign(this.gameObject);
        }

        private void InitializeCarLocationProbabilities(int numberOFBins, float rangeMin, float rangeMax)
        {
            _carLocationProbabilities = new double[numberOFBins];
            _estimatedVelocity = 0;

            for (int i = 0; i < numberOFBins; i++)
            {
                if (PositionConverter.ContinuousValueToBin(transform.localPosition.x, rangeMin, rangeMax, numberOFBins) == i)
                {
                    _carLocationProbabilities[i] = 1;
                }
                else
                {
                    _carLocationProbabilities[i] = 0;
                }
            }
        }

        protected override void OnFixedUpdate()
        {
            base.OnFixedUpdate();

            UpdateBeliefState();
            UpdateCurrentGoal();
            UpdateProjectionTravelTime();
            UpdateTensorBoard();

            //if(!_carLocationProbabilities.IsNullOrEmpty()) Debug.Log($"_entropy: {_entropy}; GetVisionFactor(): {GetVisionFactor()}; GetCarPositionProbability: {GetCarPositionProbability()}; Highest Probability: {_carLocationProbabilities.Max()}; IsVisible: {IsVisible}; PositionAware: {GetCarBin() == GetCarBeliefBin()}; GetDistanceBetweenTrueAndBeliefPosition(): {GetDistanceBetweenTrueAndBeliefPosition()}");
        }

        protected override Vector3 GetProjectedCarPositionIn(float seconds)
        {
            Vector3 velocity = GetComponent<Rigidbody>().linearVelocity;

            Vector3 projectionDistance = new Vector3(_estimatedVelocity / UpdatePeriod, velocity.y, velocity.z) * seconds;
            Vector3 projectedCarPosition = _beliefCarPosition.transform.position + (projectionDistance.z < 4 ? new Vector3(projectionDistance.x, projectionDistance.y, 4) : projectionDistance);

            return projectedCarPosition;
        }


        private void UpdateTensorBoard()
        {
            StatsRecorder statsRecorder = Academy.Instance.StatsRecorder;
            statsRecorder.Add("Custom/BeliefEntropy", (float)_entropy01);
            statsRecorder.Add("Custom/IsVisible", IsVisible ? 1f : 0f);
            statsRecorder.Add("Custom/VisionFactor", GetVisionFactor());
            statsRecorder.Add("Custom/CarPositionProbability", (float)GetCarPositionProbability());
            statsRecorder.Add("Custom/PositionAware", GetCarBin() == GetCarBeliefBin() ? 1f : 0f);
            statsRecorder.Add("Custom/DistanceBetweenTrueAndBeliefPosition", GetDistanceBetweenTrueAndBeliefPosition());
        }

        private void UpdateBeliefState()
        {
            _updateTimer += Time.fixedDeltaTime;

            if (UpdatePeriod < _updateTimer)
            {
                _updateTimer = 0;

                UpdateCarLocationProbabilities();
            }

            _beliefCarPosition.transform.localPosition = new Vector3(GetCarBeliefPositionOnXAxis(), transform.localPosition.y, transform.localPosition.z);

            if (ShowBeliefState)
            {
                SpeedText.text = GameManager.CurrentObservedTargetSpeed.ToString();
            }
        }

        //Updates the s_carLocationProbabilities based on the following formula: b`(s_) = O(s,a,o) SUM(s_e_S){ T(s,a,s_)*b(s)}
        private void UpdateCarLocationProbabilities()
        {
            //_estimatedVelocity is only updated based on the true velocity if the current instance is active
            if (IsVisible || IsAutonomous)
            {
                _estimatedVelocity = GetComponent<Rigidbody>().linearVelocity.x * UpdatePeriod;
                _currentSigmaMean = SigmaMean;
            }
            else
            {
                float currentVelocity = IsActive && !UseEstimatedVelocity ? GetComponent<Rigidbody>().linearVelocity.x * UpdatePeriod : _estimatedVelocity;

                _currentSigmaMean = _currentSigmaMean / 2;

                //adding inaccuracy every step the focus is not on the task
                NormalDistribution normalDistributionMeanX = new NormalDistribution(currentVelocity, _currentSigmaMean);

                float meanX = (float)normalDistributionMeanX.Sample(_rand);

                _estimatedVelocity = meanX;
            }

            float[] normal = CRUtil.GetNormalDistributionForVelocity(NumberOfSamples, UseSampleVelocity ? _estimatedVelocity : GetComponent<Rigidbody>().linearVelocity.x * UpdatePeriod, Sigma, _rand);

            double[] currentCarLocationProbabilities = (double[])_carLocationProbabilities.Clone();

            NativeArray<float> normalNative = new NativeArray<float>(normal, Allocator.TempJob);
            NativeArray<double> currentCarLocationProbabilitiesNative = new NativeArray<double>(currentCarLocationProbabilities, Allocator.TempJob);
            NativeArray<double> carLocationProbabilitiesNative = new NativeArray<double>(NumberOfBins, Allocator.TempJob);

            ObjectIn1DLocationProbabilitiesUpdateJob carLocationProbabilitiesUpdateJob = new()
            {
                NormalDistributionForVelocity = normalNative,
                CurrentObjectLocationProbabilities = currentCarLocationProbabilitiesNative,
                ObjectLocationProbabilities = carLocationProbabilitiesNative,
                RangeMin = RANGEMIN,
                RangeMax = RANGEMAX,
                NumberOFBins = NumberOfBins,
                ObjectPosition = PositionConverter.ContinuousValueToBinCenter(transform.localPosition.x, RANGEMIN, RANGEMAX, NumberOfBins),
                IsVisibleInstance = IsVisible,
                ObservationProbability = ObservationProbability
            };

            JobHandle jobHandle = carLocationProbabilitiesUpdateJob.Schedule(NumberOfBins, 16);
            jobHandle.Complete();

            //direct assignment of the array would overwrite the reference to the original array (e.g. reference of subclass)
            Array.Copy(carLocationProbabilitiesNative.ToArray(), _carLocationProbabilities, NumberOfBins);

            //Normalize the updated belief b`(s_)
            double sum = _carLocationProbabilities.Sum();

            if (sum == 0)
            {
                Debug.LogError("The sum of probabilities is equal to 0. Usually this can happen when the a velocity value of the normal distribution is to big resulting in an index error in the edge bin correction logic. Try to reduce the sigma value.");
            }

            for (int i = 0; i < NumberOfBins; i++)
            {
                _carLocationProbabilities[i] = _carLocationProbabilities[i] / sum;
            }

            _entropy01 = Util.Entropy01(_carLocationProbabilities);
            normalNative.Dispose();
            currentCarLocationProbabilitiesNative.Dispose();
            carLocationProbabilitiesNative.Dispose();
        }

        private float GetTimeToReachObjectZ(GameObject gameObject)
        {
            Vector3 velocity = GetComponent<Rigidbody>().linearVelocity;

            Renderer renderer = gameObject.GetComponent<Renderer>();
            Vector3 center = renderer.bounds.center;
            float halfLength = renderer.bounds.size.z * 0.5f;
            Vector3 nearEdge = gameObject.transform.position - gameObject.transform.forward * halfLength;

            float distanceZ = Mathf.Abs(nearEdge.z - transform.position.z);
            
            if (velocity.z < 0.01)
            {
                return 0;
            }

            return distanceZ / Mathf.Abs(velocity.z);
        }

        private double GetCarPositionProbability()
        {
            if (_carLocationProbabilities.IsNullOrEmpty())
            {
                return 0;
            }

            return _carLocationProbabilities[GetCarBin()];
        }

        private int GetCarBin()
        {
            return PositionConverter.ContinuousValueToBin(PositionConverter.ContinuousValueToBinCenter(transform.localPosition.x, RANGEMIN, RANGEMAX, NumberOfBins), RANGEMIN, RANGEMAX, NumberOfBins);
        }

        private int GetCarBeliefBin()
        {
            if (_carLocationProbabilities == null)
            {
                return -1;
            }

            double maxValue = _carLocationProbabilities.Max();
            int maxIndex = _carLocationProbabilities.ToList().IndexOf(maxValue);

            return maxIndex;
        }

        private float GetDistanceBetweenTrueAndBeliefPosition()
        {
            return Math.Abs(GetCarBeliefPositionOnXAxis() - transform.position.x);
        }
    }
}
