using System;
using UnityEngine;
using Random = System.Random;

namespace Environment.BeliefState
{
    public struct KalmanState2D
    {
        /// <summary>
        /// The distance value.
        /// </summary>
        public float Distance { get; set; }
        
        /// <summary>
        /// The variance associated with the distance.
        /// </summary>
        public float DistanceVariance { get; set; }
        
        /// <summary>
        /// The rate of change or derivative of the distance, i.e., the velocity.
        /// </summary>
        public float Velocity { get; set; }
        
        /// <summary>
        /// The variance associated with the derivative.
        /// </summary>
        public float VelocityVariance { get; set; }
        
        /// <summary>
        /// The covariance between distance and velocity.
        /// </summary>
        public float Covariance { get; set; }
    }

    public class KalmanFilter2D : BelievableObject<KalmanState2D>
    {
        private const float EntropyConstant = 2.83787706641f; // Math.Log(2 * Math.PI * Math.E)
        private const float InitialVarianceMean = 100.0f;
        private const float InitialVarianceDerivative = 100.0f;
        private const float InitialCovariance = 0.0f;
        private const float DistanceSigmaFact = 0.07f;
        private const float ProcessNoise = 0.025f; 
        
        private static readonly float EntropyMin = 0.0f;
        private static readonly float EntropyMax = EntropyConstant + 0.5f * Mathf.Log(InitialVarianceMean * InitialVarianceDerivative + InitialCovariance * InitialCovariance);
        private static readonly float EntropyRange = EntropyMax - EntropyMin;
        
        private float _distance;
        private float _velocity;

        // covariance matrix
        private float _p00;
        private float _p01;
        private float _p10;
        private float _p11;

        private Random _rand;
        private Rigidbody _rb;

        private Rigidbody RBody => _rb ??= GetComponent<Rigidbody>();
        
        public float Distance => _distance;
        public float Velocity => _velocity;
        public float Entropy
        {
            get
            {
                float detP = _p00 * _p11 - _p01 * _p01;
                if (detP < 1e-12f) return float.NegativeInfinity;
                return EntropyConstant + 0.5f * Mathf.Log(detP);
            }
        }

        public override float Entropy01 => (Entropy - EntropyMin) / EntropyRange;
        
        public override void InitBeliefState(Random rand, BelievableObjectConfig believableObjectConfig)
        {
            _distance = 0.0f;
            _velocity = 0.0f;
            _p00 = InitialVarianceMean;
            _p01 = InitialCovariance;
            _p10 = InitialCovariance;
            _p11 = InitialVarianceDerivative;
            _rand = rand;
            BelievableObjectConfig = believableObjectConfig;
        }
        
        public void AddObservation(float distance, float variance, float dt, float pn = ProcessNoise)
        {
            float distPred = _distance + _velocity * dt;
            float velocityPred = _velocity;

            float q00 = pn * dt * dt * dt * dt / 4f;
            float q01 = pn * dt * dt * dt / 2f;
            float q10 = q01;
            float q11 = pn * dt * dt;

            float pp00 = _p00 + dt * _p10 + dt * _p01 + dt * dt * _p11 + q00;
            float pp01 = _p01 + dt * _p11 + q01;
            float pp10 = _p10 + dt * _p11 + q10;
            float pp11 = _p11 + q11;

            float innovation = distance - distPred;
            float s = pp00 + variance; // innovation covariance

            // kalman gains
            float k0 = pp00 / s;
            float k1 = pp10 / s;

            _distance = distPred + k0 * innovation;
            _velocity = velocityPred + k1 * innovation;

            // update covariance
            _p00 = (1 - k0) * pp00;
            _p01 = (1 - k0) * pp01;
            _p10 = pp10 - k1 * pp00;
            _p11 = pp11 - k1 * pp01;
        }
        
        public void UpdatePrediction(float dt, float pn = ProcessNoise)
        {
            _distance += _velocity * dt;

            float q00 = pn * dt * dt * dt * dt / 4f;
            float q01 = pn * dt * dt * dt / 2f;
            float q10 = q01;
            float q11 = pn * dt * dt;

            float pp00 = _p00 + dt * _p10 + dt * _p01 + dt * dt * _p11 + q00;
            float pp01 = _p01 + dt * _p11 + q01;
            float pp10 = _p10 + dt * _p11 + q10;
            float pp11 = _p11 + q11;

            _p00 = pp00;
            _p01 = pp01;
            _p10 = pp10;
            _p11 = pp11;
        }
        
        public override void UpdateBeliefState(float updateTime)
        {
            if (IsVisible) // observed
            {
                float x = transform.localPosition.x;
                float sigma = DistanceSigmaFact * x;
                float variance = sigma * sigma;
                AddObservation(x, variance, updateTime);
                EstimatedVelocity = RBody.linearVelocity.x * updateTime;
            }
            else // not observed
            {
                UpdatePrediction(updateTime);
                EstimatedVelocity = _velocity;
            }
        }
        
        public override KalmanState2D GetBeliefState()
        {
            return new KalmanState2D()
            {
                Distance = _distance,
                DistanceVariance = _p00,
                Velocity = _velocity,
                VelocityVariance = _p11,
                Covariance = _p01, // or p10 as P is symmetric
            };
        }
        
        public override double GetProbabilityForTrueState()
        {
            // evaluating a 1D Gaussian PDF
            double trueDistance = transform.localPosition.x;
            
            double diff = trueDistance - _distance;
            double exponent = -(diff * diff) / (2.0 * _p00);
            double normalizer = 1.0 / Math.Sqrt(2.0 * Math.PI * _p00);

            return normalizer * Math.Exp(exponent);
        }

        public override bool IsBeliefStateEqualToTrueState()
        {
            return Mathf.Approximately(_distance, transform.localPosition.x);
        }
    }
}