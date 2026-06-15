from flask import Flask, request, jsonify
from flask_cors import CORS
import pandas as pd
from prophet import Prophet


app = Flask(__name__)
CORS(app)

@app.route('/forecast', methods=['POST'])
def forecast():
    data = request.json
    if not data:
        return jsonify({"error": "No input data"}), 400

    df = pd.DataFrame(data)
    # Expect df columns to be ['ds', 'y']
    df.columns = ['ds', 'y']
    df['ds'] = pd.to_datetime(df['ds'])

    model = Prophet()
    model.fit(df)
    future = model.make_future_dataframe(periods=30)
    forecast = model.predict(future)
    result = forecast[['ds', 'yhat']].tail(30)
    # Convert ds to ISO string for JSON
    result['ds'] = result['ds'].dt.strftime('%Y-%m-%d')
    return jsonify(result.to_dict(orient='records'))


if __name__ == '__main__':
    app.run(host='127.0.0.1', port=5000)
