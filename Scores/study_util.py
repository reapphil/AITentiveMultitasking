import pandas as pd
import numpy as np
from scipy.stats.mstats import gmean


def calculate_mean(grouped_data, mean_type='arithmetic'):
    grouped_data = grouped_data.replace(0, 1e-10).dropna()

    if mean_type == 'arithmetic':
        return grouped_data.mean()
    elif mean_type == 'geometric':
        return gmean(grouped_data)


def transform_experiment(df, values, mean_type='arithmetic'):
    df = df[df['Aborted'] == False]

    grouped = df.groupby(['PlayerName', 'ModelName'])[values]
    pivoted = grouped.apply(lambda x: calculate_mean(x, mean_type))

    pivoted = pivoted.reset_index().pivot(index='PlayerName', columns='ModelName')

    return pivoted