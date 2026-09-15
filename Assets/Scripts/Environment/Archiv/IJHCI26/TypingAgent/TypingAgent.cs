namespace IJHCI26
{
    using Algorithms;
    using Newtonsoft.Json;
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text.RegularExpressions;
    using TMPro;
    using Unity.MLAgents.Actuators;
    using Unity.MLAgents.Policies;
    using Unity.MLAgents.Sensors;
    using UnityEngine;
    using UnityEngine.InputSystem;



    [Serializable, JsonObject]
    public class TypingAgent : Task
    {
        [field: SerializeField, ProjectAssign]
        public bool ShowFingerPosition { get; set; }

        [field: SerializeField, ProjectAssign]
        public string QuizName { get; set; } = "quiz1.csv";

        [field: SerializeField, Tooltip("Used to determine the ppi of the screen needed to accurately calculate the distances of the finger movement."), ProjectAssign]
        public int ScreenWidthPixel { get; set; } = 0;

        [field: SerializeField, Tooltip("Used to determine the ppi of the screen needed to accurately calculate the distances of the finger movement."), ProjectAssign]
        public int ScreenHightPixel { get; set; } = 0;

        [field: SerializeField, Tooltip("Used to determine the ppi of the screen needed to accurately calculate the distances of the finger movement."), ProjectAssign]
        public float ScreenDiagonalInch { get; set; } = 0;

        public TextMeshProUGUI QuestionText;

        public TextMeshProUGUI AnswerText;

        public VisualStateSpace FingerPositionStateSpace;

        public KeyboardScript KeyboardScript;

        public override int DecisionPeriod 
        { 
            get 
            { 
                return 0; 
            } 
        }

        public override bool IsIdle
        {
            get
            {
                return base.IsIdle;
            }
            set
            {
                base.IsIdle = value;
                if (!value) 
                {
                    _typingMetrics.StartTyping();
                }
            }
        }

        public override bool IsPaused 
        { 
            get => base.IsPaused;

            set 
            { 
                base.IsPaused = value;

                if (value)
                {
                    _typingMetrics.PauseTyping();
                }
                else
                {
                    _typingMetrics.ResumeTyping();
                }
            } 
        }

        public override IStateInformation StateInformation
        {
            get
            {
                _typingStateInformation ??= new TypingStateInformation();

                string targetText = _currentQnA != null ? _currentQnA.Answer : "";

                _typingStateInformation.FingerVelocityX = _lastFingerVelocity.x;
                _typingStateInformation.FingerVelocityY = _lastFingerVelocity.y;
                _typingStateInformation.LastPressedButton = _lastPressedButtonStateInformation != _lastPressedButton ? _lastPressedButtonStateInformation : '\0';
                _typingStateInformation.WrittenText = AnswerText.text;
                _typingStateInformation.TargetText = targetText;
                _typingStateInformation.LevenshteinDistance = TextDistance.CalculateLevenshtein(targetText.ToLower(), AnswerText.text.ToLower());

                _lastPressedButtonStateInformation = _lastPressedButton;
                _lastFingerVelocity = Vector2.zero;
                return _typingStateInformation;
            }
            set
            {
                _typingStateInformation = value as TypingStateInformation;
            }
        }

        public override Dictionary<string, double> Performance => _typingMetrics != null ? _typingMetrics.Performance: null;

        public override Dictionary<string, string> PerformanceNotes => new()
        {
            { "WrittenAnswer", AnswerText.text.ToLower() },
            { "CorrectAnswer", _currentQnA != null ? _currentQnA.Answer.ToLower() : "" }
        };

        public override string StateDescription 
        { 
            get
            { 
                if (AnswerText == null || AnswerText.text == "")
                {
                    return "New Conversation...";
                }
                else
                {
                    return AnswerText.text;
                }
            }
        }

        protected QnA _currentQnA;

        protected string _previousAnswer;

        protected int _startingButton;
        
        protected float _timeOfEpisode;


        private TypingMetrics _typingMetrics;

        private List<QnA> _qnAs;

        private static System.Random _rnd = new System.Random();

        private FadeImageAnimation _correctImageAnimation;

        private FadeImageAnimation _wrongImageAnimation;

        private TypingStateInformation _typingStateInformation;

        private int _previousLevenshteinDistance = 0;

        private char _lastPressedButton;

        private char _lastPressedButtonStateInformation;

        private Vector2 _lastFingerVelocity;


        /// <summary>
        /// Will not be called in heuristic mode
        /// </summary>
        /// <param name="actionBuffers"></param>
        public override void OnActionReceivedInternal(ActionBuffers actionBuffers)
        {
            IsTaskProcessed = true;
            List<dynamic> actions = new();
            var discreteActionsOut = actionBuffers.DiscreteActions;

            int index = actionBuffers.DiscreteActions[0];
            actions.Add(index);

            ITask.InvokeOnAction(actions, this);

            if (IsActive || IsAutonomous)
            {
                FingerPositionStateSpace.ActivateSingleElement(index);
                FingerPositionStateSpace.VisualElements[index].GetComponent<UnityEngine.UI.Button>().onClick.Invoke();

                if (ShowFingerPosition) { ProjectImage(FingerPositionStateSpace, "FingerClick"); }

                float reward = GetReward();
                SetReward(reward);
            }
        }

        public override void CollectObservations(VectorSensor sensor)
        {
            AddTrueObservationsToSensor(sensor);
        }

        public override void AddTrueObservationsToSensor(VectorSensor sensor) 
        {
            sensor.AddOneHotObservation((int)_lastPressedButton, 128);
            sensor.AddObservation(AnswerText.text.Length/ (float)_currentQnA.Answer.Length);
            sensor.AddObservation(_typingMetrics.GetTypingDurationExcludingPausedTime());
        }

        public override void OnMove(InputValue value) { }

        public override void UpdateDifficultyLevel() { }

        //reward b
        public void Enter()
        {
            float reward = GetFinalReward();
            
            SetReward(reward);
            TaskRewardForFocusAgent.Enqueue((reward, Priority));
            float supervisorReward = 2 * (AnswerText.text.Length - TextDistance.CalculateLevenshtein(_currentQnA.Answer.ToLower(), AnswerText.text.ToLower())) - _typingMetrics.GetTypingDurationExcludingPausedTime(); //float supervisorReward = _typingMetrics.GetGrossWPM() * _typingMetrics.GetFinalAccuracy();
            TaskRewardForSupervisorAgent.Enqueue((supervisorReward, Priority));
            //Debug.Log($"SupervisorReward: {supervisorReward}; Priority: {Priority}");

            Debug.Log($" Finale Reward: {reward}, Total reward of episode: {GetCumulativeReward()}.");
            _typingMetrics.EndTyping();

            HandleTaskTermination();
        }

        public float GetFinalReward()
        {
            float reward;

            float levenshteinDistance = TextDistance.CalculateLevenshtein(_currentQnA.Answer.ToLower(), AnswerText.text.ToLower());
            float frequencyDistance = TextDistance.CalculateLetterFrequencyDistance(AnswerText.text.ToLower(), _currentQnA.Answer.ToLower());

            reward = _currentQnA.Answer.Length - levenshteinDistance/2 - frequencyDistance;
            //distance to answer length reward dependent on time
            reward *= reward < 0 ? MaximizeAtC(AnswerText.text.Length, 0, 3f, 0.1f) : MaximizeAtC(AnswerText.text.Length, _currentQnA.Answer.Length, _currentQnA.Answer.Length/_timeOfEpisode, 0.02f) * GetNumberOfCorrectLetters(AnswerText.text);
            reward = _currentQnA.Answer.ToLower() == AnswerText.text.ToLower() ? reward * 2 : reward;

            return reward;
        }

        public override void OnEpisodeBegin()
        {
            base.OnEpisodeBegin();
            Debug.Log("Begin Episode");

            int r = _rnd.Next(_qnAs.Count);

            _currentQnA = _qnAs[r];

            _previousAnswer = "";
            AnswerText.text = "";
            QuestionText.text = _currentQnA.Question;
            _timeOfEpisode = 0;

            _typingMetrics = new();
            _previousLevenshteinDistance = _currentQnA.Answer.Length;
            _lastPressedButton = default;
            IsTaskProcessed = false;
        }


        protected int GetNumberOfCorrectLetters(string writtenAnswer)
        {
            int correctLetters = 0;

            for (int i = 0; i < writtenAnswer.Length && i < _currentQnA.Answer.Length; i++)
            {
                if (writtenAnswer.ToLower()[i] == _currentQnA.Answer.ToLower()[i])
                {
                    correctLetters += 1;
                }
                else
                {
                    break;
                }
            }

            return correctLetters;
        }

        protected override void OnEnable()
        {
            Canvas.ForceUpdateCanvases();
            _qnAs = Util.ReadDatafromCSV<QnA>(Path.Combine(Application.streamingAssetsPath, QuizName));
            _correctImageAnimation = transform.GetChildInHierarchyByName("Correct").GetComponent<FadeImageAnimation>();
            _wrongImageAnimation = transform.GetChildInHierarchyByName("Wrong").GetComponent<FadeImageAnimation>();
            FingerPositionStateSpace.ActivateElement(_startingButton);

            Supervisor.SupervisorAgent.EndEpisodeEvent += CatchEndEpisode;
            _startingButton = GetComponent<BehaviorParameters>().BehaviorType == BehaviorType.HeuristicOnly ? 30 : 14;

            base.OnEnable();
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            Supervisor.SupervisorAgent.EndEpisodeEvent -= CatchEndEpisode;
        }

        protected void ProjectImage(VisualStateSpace visualStateSpace, string imageName= "Finger")
        {
            Transform fingerCanvas = transform.GetChildByName("FingerCanvas");

            foreach (Transform child in fingerCanvas)
            {
                child.gameObject.SetActive(false);
            }

            if(visualStateSpace.GetFirstActiveElement() != null)
            {
                Vector3 position = visualStateSpace.GetFirstActiveElement().transform.position;
                GameObject fingerImage = fingerCanvas.GetChildByName(imageName).gameObject;
                fingerImage.SetActive(true);
                fingerImage.transform.position = position;
            }
        }

        protected char GetTarget(string targetString, string currentString)
        {
            char result;

            if (currentString.Length <= targetString.Length && (currentString.Length == 0 || currentString.ToLower() == targetString[..(currentString.Length)].ToLower()))
            {
                if (currentString.Length == targetString.Length)
                {
                    result = '\n';
                }
                else
                {
                    result = Char.ToLower(targetString[currentString.Length]);
                }
            }
            else
            {
                result = '\x7F';
            }

            if (GetButton(result) == null)
            {
                Debug.LogWarning($"Belief target is null: Target String: {targetString}, Current String: {currentString}");
                EndEpisode();
            }

            return result;
        }

        protected GameObject GetTargetButton(string targetString, string currentString)
        {
            char target = GetTarget(targetString, currentString);

            foreach (GameObject gameObject in FingerPositionStateSpace.VisualElements)
            {
                if (GetButtonStringValue(gameObject) == target.ToString())
                {
                    return gameObject;
                }
            }

            return null;
        }

        protected bool IsButtonVisible(char button)
        {
            foreach (GameObject gameObject in FingerPositionStateSpace.VisualElements)
            {
                if (GetButtonCharValue(gameObject) == Char.ToLower(button))
                {
                    if (gameObject.activeInHierarchy)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        protected float GetReward()
        {
            int reward;

            if (KeyboardScript.LastPressedButton == GetTarget(_currentQnA.Answer.ToLower(), _previousAnswer.ToLower()))
            {
                reward = 1;
            }
            else
            {
                reward = -1;
            }

            _previousAnswer = AnswerText.text;

            return reward;
        }

        protected GameObject GetButton(char button)
        {
            foreach (GameObject gameObject in FingerPositionStateSpace.VisualElements)
            {
                if (GetButtonCharValue(gameObject) == Char.ToLower(button))
                {
                    return gameObject;
                }
            }

            return null;
        }

        protected string GetButtonStringValue(GameObject gameObject)
        {
            if (gameObject == null)
            {
                return "\x00";
            }

            string st = gameObject.name;
            string start = "Button (";

            int pFrom = st.IndexOf(start) + start.Length;
            int pTo = st.LastIndexOf(")");

            return st.Substring(pFrom, pTo - pFrom);
        }

        protected char GetButtonCharValue(GameObject gameObject)
        {
            string st = GetButtonStringValue(gameObject);

            return char.Parse(Regex.Unescape(st));
        }

        protected void UpdateTypingMetricKeystroke()
        {
            int levenshteinDistance = TextDistance.CalculateLevenshtein(_currentQnA.Answer.ToLower(), AnswerText.text.ToLower());

            if (_previousLevenshteinDistance > levenshteinDistance)
            {
                _typingMetrics.RecordCorrectKeystroke();
            }
            else
            {
                _typingMetrics.RecordIncorrectKeystroke();
            }

            _previousLevenshteinDistance = levenshteinDistance;
        }

        protected void UpdateTypingMetric(TypingMetrics typingMetric)
        {
            typingMetric.TargetSentence = _currentQnA.Answer;
            typingMetric.CurrentSentence = AnswerText.text;
            typingMetric.Priority = Priority;
        }

        protected override void OnUpdate()
        {
            if (!IsIdle)
            {
                UpdateTypingMetric(_typingMetrics);
            }

            if (KeyboardScript.ButtonWasPressed)
            {
                KeyboardScript.ButtonWasPressed = false;
                UpdateStateInformation();
                UpdateTypingMetricKeystroke();
            }
        }


        protected override void OnFixedUpdate()
        {
            if (GetComponent<BehaviorParameters>().BehaviorType != BehaviorType.HeuristicOnly)
            {
                RequestSimpleDecision();
            }
       
            _timeOfEpisode += Time.fixedDeltaTime;
        }

        protected void HandleTaskTermination()
        {
            EndEpisode();
            Debug.Log("End Episode: Enter button was pressed.");
        }

        private void RequestSimpleDecision()
        {
            if (IsAutonomous || IsActive)
            {
                RequestDecision();
            }
        }

        private void UpdateStateInformation()
        {
            ITask.InvokeOnAction(new(), this);

            char pressedButton = KeyboardScript.LastPressedButton;
            _lastFingerVelocity = GetButton(_lastPressedButton) == null ? new Vector2(-999, -999) : FingerPositionStateSpace.GetScreenCoordinatesForGameObject(GetButton(pressedButton)) - FingerPositionStateSpace.GetScreenCoordinatesForGameObject(GetButton(_lastPressedButton));
            _lastPressedButton = pressedButton;
        }

        private void CatchEndEpisode(object sender, bool aborted)
        {
            EndEpisode();
        }

        /// <summary>
        /// Function to maximize a function at a certain point c
        /// </summary>
        /// <param name="x"></param>
        /// <param name="c">Point of maximum</param>
        /// <param name="C">Maximum value of c</param>
        /// <param name="k">Slope</param>
        /// <returns>The computed function value, which is a maximum at 'c' and converges to 0 as x moves away from 'c'.</returns>
        private float MaximizeAtC(float x, float c, float C, float k)
        {
            return C / (1 + k * (float)Math.Pow(x - c, 2));
        }
    }


    public class QnA
    {
        public QnA() { }

        public string Question { get; set; }

        public string Answer { get; set; }
    }
}
