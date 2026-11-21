import json
import os
import subprocess
from datetime import datetime
from pathlib import Path
import logging
import sys
import shutil

# Create logs directory with better error handling
def setup_logging():
    """Setup logging directory and configuration"""
    try:
        log_dir = Path(__file__).parent.parent / "Backups" / "Logs"
        log_dir.mkdir(parents=True, exist_ok=True)
        
        logging.basicConfig(
            filename=log_dir / f"db_backup_{datetime.now().strftime('%Y-%m-%d')}.log",
            level=logging.INFO,
            format="%(asctime)s - %(levelname)s - %(message)s"
        )
        return True
    except Exception as e:
        print(f"Error setting up logging: {str(e)}")
        return False

setup_logging()

def find_mysqldump():
    """Find mysqldump executable path"""
    # Try to find in PATH first
    mysqldump_path = shutil.which("mysqldump")
    if mysqldump_path:
        logging.info(f"Found mysqldump in PATH: {mysqldump_path}")
        return mysqldump_path
    
    # Common Windows installation paths
    common_paths = [
        r"C:\Program Files\MySQL\MySQL Server 8.0\bin\mysqldump.exe",
        r"C:\Program Files\MySQL\MySQL Server 5.7\bin\mysqldump.exe",
        r"C:\Program Files (x86)\MySQL\MySQL Community Server 8.0\bin\mysqldump.exe",
        r"C:\Program Files (x86)\MySQL\MySQL Community Server 5.7\bin\mysqldump.exe",
        r"C:\Program Files\MySQL\MySQL Workbench 8.0\mysqldump.exe",
    ]
    
    logging.info("Searching for mysqldump in common locations...")
    for path in common_paths:
        logging.info(f"  Checking: {path}")
        if Path(path).exists():
            logging.info(f"Found mysqldump at: {path}")
            return path
    
    logging.error("mysqldump not found in PATH or common installation directories")
    return None

def load_connection_string():
    """Load connection string from appsettings.json"""
    try:
        # Look for appsettings.json in multiple locations
        config_paths = [
            Path(__file__).parent.parent / "appsettings.json",  # Project root (PrintTrack folder)
            Path(__file__).parent / "appsettings.json",  # PythonAPI folder
            Path.cwd() / "appsettings.json",  # Current working directory
        ]
        
        logging.info(f"Looking for appsettings.json in:")
        for path in config_paths:
            logging.info(f"  - {path.resolve()}")
        
        for config_path in config_paths:
            logging.info(f"Checking: {config_path.resolve()}")
            if config_path.exists():
                logging.info(f"Found config at: {config_path.resolve()}")
                try:
                    with open(config_path, "r", encoding='utf-8-sig') as f:
                        file_content = f.read()
                        logging.info(f"File size: {len(file_content)} bytes")
                        
                        if not file_content.strip():
                            logging.warning(f"Config file is empty: {config_path}")
                            continue
                        
                        config = json.loads(file_content)
                        conn_string = config.get("ConnectionStrings", {}).get("DefaultConnection")
                        
                        if conn_string:
                            logging.info(f"Connection string loaded successfully from {config_path}")
                            return conn_string
                        else:
                            logging.warning(f"ConnectionStrings.DefaultConnection not found in {config_path}")
                except json.JSONDecodeError as je:
                    logging.error(f"JSON decode error in {config_path}: {str(je)}")
                    continue
                except Exception as e:
                    logging.error(f"Error reading {config_path}: {str(e)}")
                    continue
        
        logging.error("Connection string not found in any appsettings.json location")
        return None
        
    except Exception as e:
        logging.error(f"Error loading connection string: {str(e)}")
        return None

def parse_connection_string(con_string):
    """Parse MySQL connection string"""
    parts = {}
    for item in con_string.split(';'):
        item = item.strip()
        if '=' in item:
            key, value = item.split('=', 1)
            parts[key.strip()] = value.strip()
    
    logging.info(f"Parsed connection string keys: {list(parts.keys())}")
    return parts

def backup_database(db_config):
    """Execute database backup using mysqldump"""
    try:
        # Find mysqldump executable
        mysqldump_path = find_mysqldump()
        if not mysqldump_path:
            error_msg = "mysqldump not found. Please ensure MySQL Server is installed with command-line tools."
            logging.error(error_msg)
            return {"success": False, "error": error_msg}
        
        backup_dir = Path(__file__).parent.parent / "Backups" / "data"
        backup_dir.mkdir(parents=True, exist_ok=True)
        
        timestamp = datetime.now().strftime('%Y%m%d_%H%M%S')
        backup_file = backup_dir / f"printtrackdb_backup_{timestamp}.sql"
        
        # Extract database config with fallback values
        host = db_config.get('Server', db_config.get('Host', 'localhost'))
        port = db_config.get('port', '3306')
        user = db_config.get('User', 'root')
        password = db_config.get('Password', '')
        database = db_config.get('Database', 'printtrackdb')
        
        logging.info(f"Preparing backup with config:")
        logging.info(f"  Host: {host}")
        logging.info(f"  Port: {port}")
        logging.info(f"  Database: {database}")
        logging.info(f"  User: {user}")
        logging.info(f"  mysqldump path: {mysqldump_path}")
        logging.info(f"  Output: {backup_file}")
        
        # Build mysqldump command with full path
        cmd = [
            mysqldump_path,
            f"--user={user}",
            f"--password={password}",
            f"--host={host}",
            f"--port={port}",
            "--single-transaction",
            "--quick",
            "--lock-tables=false",
            database
        ]
        
        logging.info(f"Executing mysqldump command")
        
        # Execute backup with output redirection
        with open(backup_file, 'w', encoding='utf-8-sig') as backup_file_handle:
            result = subprocess.run(cmd, stdout=backup_file_handle, stderr=subprocess.PIPE, text=True)
        
        if result.returncode != 0:
            error_msg = result.stderr or "Unknown error"
            logging.error(f"Backup failed with return code {result.returncode}: {error_msg}")
            return {"success": False, "error": error_msg}
        
        # Verify file was created
        if backup_file.exists():
            file_size_mb = backup_file.stat().st_size / (1024 * 1024)
            logging.info(f"Database backup successful!")
            logging.info(f"   File: {backup_file}")
            logging.info(f"   Size: {file_size_mb:.2f} MB")
            return {
                "success": True, 
                "file": backup_file.name, 
                "timestamp": timestamp,
                "size_mb": round(file_size_mb, 2)
            }
        else:
            logging.error("Backup file was not created")
            return {"success": False, "error": "Backup file was not created"}
        
    except Exception as e:
        logging.error(f"Unexpected error during backup: {str(e)}")
        import traceback
        logging.error(traceback.format_exc())
        return {"success": False, "error": str(e)}

def cleanup_old_backups(days_to_keep=30):
    """Remove backups older than specified days"""
    try:
        backup_dir = Path(__file__).parent.parent / "Backups" / "data"
        
        if not backup_dir.exists():
            logging.info("Backup directory does not exist, skipping cleanup")
            return 0
        
        cutoff_time = datetime.now().timestamp() - (days_to_keep * 86400)
        
        deleted_count = 0
        for backup_file in backup_dir.glob("*.sql"):
            if os.path.getctime(backup_file) < cutoff_time:
                try:
                    backup_file.unlink()
                    deleted_count += 1
                    logging.info(f"Deleted old backup: {backup_file.name}")
                except Exception as e:
                    logging.warning(f"Could not delete {backup_file.name}: {str(e)}")
        
        if deleted_count > 0:
            logging.info(f"Cleanup complete: {deleted_count} old backups removed")
        
        return deleted_count
    except Exception as e:
        logging.error(f"Cleanup failed: {str(e)}")
        return 0

def main():
    """Main backup orchestration"""
    logging.info("=" * 50)
    logging.info("Database Backup Started")
    logging.info("=" * 50)
    
    try:
        # Load connection string from appsettings.json
        conn_string = load_connection_string()
        
        if not conn_string:
            error_msg = "Connection string not configured in appsettings.json"
            logging.error(error_msg)
            return {"success": False, "error": error_msg}
        
        # Parse connection details
        db_config = parse_connection_string(conn_string)
        
        # Validate required fields
        if not db_config.get('Database'):
            error_msg = "Database name not specified in connection string"
            logging.error(error_msg)
            return {"success": False, "error": error_msg}
        
        # Execute backup
        result = backup_database(db_config)
        
        if result.get("success"):
            # Cleanup old backups
            cleanup_old_backups(days_to_keep=30)
        
        logging.info("=" * 50)
        logging.info("Database Backup Completed")
        logging.info("=" * 50)
        return result
        
    except Exception as e:
        logging.error(f"Fatal error: {str(e)}")
        import traceback
        logging.error(traceback.format_exc())
        return {"success": False, "error": str(e)}

if __name__ == "__main__":
    result = main()
    print(json.dumps(result))
    sys.exit(0 if result.get("success") else 1)