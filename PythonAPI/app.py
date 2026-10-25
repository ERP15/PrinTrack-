from unittest import result
from flask import Flask, request, jsonify
from flask_cors import CORS
import pandas as pd
from prophet import Prophet
from db_backup import main as backup_database

app = Flask(__name__)
CORS(app)


@app.route('/forecast', methods=['POST'])
def forecast():

    try:
        data = request.get_json()

        # Check if data was received
        if not data:
            return jsonify({
                "error": "No input data was received."
            }), 400

        # Convert JSON to DataFrame
        df = pd.DataFrame(data)

        # Check required columns
        if 'ds' not in df.columns or 'y' not in df.columns:
            return jsonify({
                "error": "Input data must contain 'ds' and 'y' columns."
            }), 400

        # Convert data types
        df['ds'] = pd.to_datetime(df['ds'], errors='coerce')
        df['y'] = pd.to_numeric(df['y'], errors='coerce')

        # Remove invalid rows
        df = df.dropna(subset=['ds', 'y'])

        # Sort by date
        df = df.sort_values('ds')

        # Combine duplicate dates if necessary
        df = (
            df.groupby('ds', as_index=False)['y']
            .sum()
        )

        # Minimum data requirement
        if len(df) < 14:
            return jsonify({
                "error": "At least 14 days of historical sales data are required for forecasting."
            }), 400

        # Create Prophet model
        model = Prophet(
            daily_seasonality=False,
            weekly_seasonality=True,
            yearly_seasonality=False
        )

        # Train model
        model.fit(df)

        # Generate next 30 days
        future = model.make_future_dataframe(
            periods=30,
            freq='D'
        )

        # Generate forecast
        forecast = model.predict(future)

        # Get only future 30 days
        result = forecast[
            ['ds', 'yhat', 'yhat_lower', 'yhat_upper']
        ].tail(30)

        # Format date for JSON
        result['ds'] = result['ds'].dt.strftime('%Y-%m-%d')

        # Prevent negative sales predictions
        result['yhat'] = result['yhat'].clip(lower=0)
        result['yhat_lower'] = result['yhat_lower'].clip(lower=0)
        result['yhat_upper'] = result['yhat_upper'].clip(lower=0)

        return jsonify(
            result.to_dict(orient='records')
        )

    except Exception as ex:

        print("Forecast Error:", str(ex))

        return jsonify({
            "error": str(ex)
        }), 500

@app.route('/backup-database', methods=['POST'])
def backup_endpoint():
    try:
        result = backup_database()
        status_code = 200 if result['success'] else 500
        return jsonify(result), status_code
    except Exception as ex:
        import logging
        logging.error("Backup Database Error: %s", str(ex))
        return jsonify({
            "error": str(ex)
        }), 500

if __name__ == '__main__':

    app.run(
        host='127.0.0.1',
        port=5000,
        debug=True
    )